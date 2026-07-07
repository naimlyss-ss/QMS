using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;

namespace qms_applicationidwithrunningnumber
{
    public class GenerateApplicationNumber : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity target))
            {
                return;
            }

            if (target.LogicalName != "qms_application")
            {
                return;
            }

            var factory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service =
                factory.CreateOrganizationService(context.UserId);

            var today = DateTime.UtcNow.Date;

            int nextNumber = GetNextCounter(service, today);

            target["qms_name"] =
                $"QRC{today:yyyyMMdd}-{nextNumber:D4}";
        }

        private int GetNextCounter(
            IOrganizationService service,
            DateTime today)
        {
            var query = new QueryExpression("qms_dailycounter")
            {
                ColumnSet = new ColumnSet(
                    "qms_counterdate",
                    "qms_lastnumber")
            };

            query.Criteria.AddCondition(
                "qms_counterdate",
                ConditionOperator.On,
                today);

            var counter =
                service.RetrieveMultiple(query)
                       .Entities
                       .FirstOrDefault();

            if (counter == null)
            {
                var newCounter = new Entity("qms_dailycounter");

                newCounter["qms_name"] =
                    today.ToString("yyyyMMdd");

                newCounter["qms_counterdate"] =
                    today;

                newCounter["qms_lastnumber"] =
                    1;

                try
                {
                    service.Create(newCounter);
                    return 1;
                }
                catch
                {
                    counter =
                        service.RetrieveMultiple(query)
                               .Entities
                               .FirstOrDefault();
                }
            }

            int currentNumber =
                counter.GetAttributeValue<int>("qms_lastnumber");

            int nextNumber =
                currentNumber + 1;

            var updateCounter =
                new Entity(
                    counter.LogicalName,
                    counter.Id);

            updateCounter["qms_lastnumber"] =
                nextNumber;

            service.Update(updateCounter);

            return nextNumber;
        }
    }
}