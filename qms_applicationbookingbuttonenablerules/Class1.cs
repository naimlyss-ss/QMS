using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Security.Principal;

namespace qms_bookingflags
{
    public class UpdateApplicationBookingFlags : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            var factory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service =
                factory.CreateOrganizationService(context.UserId);

            try
            {
                Guid applicationId = Guid.Empty;

                //
                // CREATE / UPDATE
                //
                if (context.MessageName == "Create" ||
                    context.MessageName == "Update")
                {
                    if (!context.InputParameters.Contains("Target"))
                        return;

                    if (!(context.InputParameters["Target"] is Entity target))
                        return;

                    if (target.LogicalName != "qms_booking")
                        return;

                    Entity booking;

                    if (context.MessageName == "Create")
                    {
                        booking = target;
                    }
                    else
                    {
                        booking = service.Retrieve(
                            "qms_booking",
                            target.Id,
                            new ColumnSet("qms_application"));
                    }

                    var appRef =
                        booking.GetAttributeValue<EntityReference>("qms_application");

                    if (appRef == null)
                        return;

                    applicationId = appRef.Id;
                }

                //
                // DELETE
                //
                else if (context.MessageName == "Delete")
                {
                    if (!context.PreEntityImages.Contains("PreImage"))
                        return;

                    Entity pre =
                        context.PreEntityImages["PreImage"];

                    var appRef =
                        pre.GetAttributeValue<EntityReference>("qms_application");

                    if (appRef == null)
                        return;

                    applicationId = appRef.Id;
                }
                else
                {
                    return;
                }

                UpdateFlags(service, applicationId);
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException(ex.Message, ex);
            }
        }

        private void UpdateFlags(
            IOrganizationService service,
            Guid applicationId)
        {
            QueryExpression query =
                new QueryExpression("qms_booking");

            query.ColumnSet =
                new ColumnSet("qms_bookingstatus");

            query.Criteria.AddCondition(
                "qms_application",
                ConditionOperator.Equal,
                applicationId);

            EntityCollection bookings =
                service.RetrieveMultiple(query);

            bool canCheckIn = false;
            bool canCheckOut = false;
            bool canCompleteQuarantine = bookings.Entities.Count > 0;

            foreach (Entity booking in bookings.Entities)
            {
                int status =
                    booking.GetAttributeValue<OptionSetValue>(
                        "qms_bookingstatus")?.Value ?? -1;

                //
                // Booking Status = 0
                //
                if (status == 0)
                    canCheckIn = true;

                //
                // Booking Status = 1
                //
                if (status == 1)
                    canCheckOut = true;

                //
                // All bookings must be 3
                //
                if (status != 3)
                    canCompleteQuarantine = false;
            }

            Entity application =
                new Entity("qms_application", applicationId);

            application["qms_cancheckin"] =
                canCheckIn;

            application["qms_cancheckout"] =
                canCheckOut;

            application["qms_cancompletequarantine"] =
                canCompleteQuarantine;

            service.Update(application);
        }
    }
}