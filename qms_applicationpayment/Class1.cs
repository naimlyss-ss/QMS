using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace qms_applicationpayment
{
    public class GeneratePaymentTransaction : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            var factory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service =
                factory.CreateOrganizationService(context.UserId);

            if (!(context.InputParameters.Contains("Target") &&
                  context.InputParameters["Target"] is Entity))
                return;

            Entity target = (Entity)context.InputParameters["Target"];

            if (target.LogicalName != "qms_application")
                return;

            if (!target.Contains("qms_step4completed"))
                return;

            bool step4Completed = target.GetAttributeValue<bool>("qms_step4completed");

            if (!step4Completed)
                return;

            Entity application = service.Retrieve(
                "qms_application",
                target.Id,
                new ColumnSet(
                    "qms_catteryaircon",
                    "qms_catteryfan",
                    "qms_kennelaircon",
                    "qms_kennelfan",
                    "qms_quarantineduration"
                )
            );

            int quarantineDays =
                application.GetAttributeValue<int?>("qms_quarantineduration") ?? 0;

            if (quarantineDays <= 0)
                throw new InvalidPluginExecutionException(
                    "Quarantine duration must be greater than zero.");

            Entity transaction = new Entity("qms_transaction");

            transaction["qms_application"] =
                new EntityReference("qms_application", application.Id);

            transaction["qms_paymentstatus"] =
                new OptionSetValue(0);

            Guid transactionId =
                service.Create(transaction);

            decimal grandTotal = 0;

            CreateTransactionItem(
                service,
                application,
                transactionId,
                "CATAIR",
                "qms_catteryaircon",
                quarantineDays,
                ref grandTotal);

            CreateTransactionItem(
                service,
                application,
                transactionId,
                "CATFAN",
                "qms_catteryfan",
                quarantineDays,
                ref grandTotal);

            CreateTransactionItem(
                service,
                application,
                transactionId,
                "KENAIR",
                "qms_kennelaircon",
                quarantineDays,
                ref grandTotal);

            CreateTransactionItem(
                service,
                application,
                transactionId,
                "KENFAN",
                "qms_kennelfan",
                quarantineDays,
                ref grandTotal);

            Entity updateTransaction = new Entity(
                "qms_transaction",
                transactionId);

            updateTransaction["qms_totalamount"] =
                new Money(grandTotal);

            service.Update(updateTransaction);
        }

        private void CreateTransactionItem(
            IOrganizationService service,
            Entity application,
            Guid transactionId,
            string feeCode,
            string quantityField,
            int quarantineDays,
            ref decimal grandTotal)
        {
            int quantity =
                application.GetAttributeValue<int?>(quantityField) ?? 0;

            if (quantity <= 0)
                return;

            QueryExpression feeQuery =
                new QueryExpression("qms_feemaster");

            feeQuery.ColumnSet = new ColumnSet(
                "qms_feemasterid",
                "qms_feename",
                "qms_amount",
                "qms_taxmaster");

            feeQuery.Criteria.AddCondition(
                "qms_feecode",
                ConditionOperator.Equal,
                feeCode);

            Entity feeMaster =
                service.RetrieveMultiple(feeQuery).Entities.Count > 0
                ? service.RetrieveMultiple(feeQuery).Entities[0]
                : null;

            if (feeMaster == null)
            {
                throw new InvalidPluginExecutionException(
                    $"Fee master not found for code {feeCode}.");
            }

            string feeName =
                feeMaster.GetAttributeValue<string>("qms_feename");

            decimal feeAmount =
                feeMaster.GetAttributeValue<Money>("qms_amount")?.Value ?? 0;

            EntityReference taxRef =
                feeMaster.GetAttributeValue<EntityReference>("qms_taxmaster");

            decimal taxRate = 0;
            decimal taxAmount = 0;

            if (taxRef != null)
            {
                Entity taxMaster = service.Retrieve(
                    "qms_taxmaster",
                    taxRef.Id,
                    new ColumnSet("qms_rate"));

                taxRate =
                    taxMaster.GetAttributeValue<decimal?>("qms_rate") ?? 0;
            }

            decimal subtotal =
                feeAmount *
                quantity *
                quarantineDays;

            taxAmount =
                subtotal * taxRate / 100;

            decimal totalAmount =
                subtotal + taxAmount;

            Entity transactionItem =
                new Entity("qms_transactionitem");

            transactionItem["qms_transaction"] =
                new EntityReference(
                    "qms_transaction",
                    transactionId);

            transactionItem["qms_feemaster"] =
                feeMaster.ToEntityReference();

            transactionItem["qms_feename"] =
                feeName;

            transactionItem["qms_amount"] =
                new Money(feeAmount);

            transactionItem["qms_quantity"] =
                quantity;

            transactionItem["qms_taxmaster"] =
                taxRef;

            transactionItem["qms_taxrate"] =
                taxRate;

            transactionItem["qms_taxamount"] =
                new Money(taxAmount);

            transactionItem["qms_totalamount"] =
                new Money(totalAmount);

            transactionItem["qms_numberofdays"] =
                quarantineDays;

            service.Create(transactionItem);

            grandTotal += totalAmount;
        }
    }
}