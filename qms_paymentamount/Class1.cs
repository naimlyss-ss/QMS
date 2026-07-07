using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace qms_paymentamount
{
    public class GetPaymentAmount : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)
                serviceProvider.GetService(typeof(IPluginExecutionContext));

            var serviceFactory = (IOrganizationServiceFactory)
                serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service = serviceFactory.CreateOrganizationService(context.UserId);

            try
            {
                if (!context.InputParameters.Contains("ApplicationId") ||
                    context.InputParameters["ApplicationId"] == null)
                {
                    throw new InvalidPluginExecutionException("ApplicationId is required.");
                }

                Guid applicationId = (Guid)context.InputParameters["ApplicationId"];

                QueryExpression query = new QueryExpression("qms_transaction")
                {
                    ColumnSet = new ColumnSet("qms_totalamount"),
                    TopCount = 1
                };

                query.Criteria.AddCondition(
                    "qms_application",
                    ConditionOperator.Equal,
                    applicationId);

                EntityCollection transactions = service.RetrieveMultiple(query);

                if (transactions.Entities.Count == 0)
                {
                    throw new InvalidPluginExecutionException(
                        "No transaction record found for the application.");
                }

                Entity transaction = transactions.Entities[0];

                decimal totalAmount = 0;

                if (transaction.Contains("qms_totalamount"))
                {
                    totalAmount = transaction.GetAttributeValue<Money>("qms_totalamount").Value;
                }

                context.OutputParameters["TotalPaymentAmount"] = totalAmount;
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException(
                    $"Error retrieving payment amount: {ex.Message}", ex);
            }
        }
    }
}