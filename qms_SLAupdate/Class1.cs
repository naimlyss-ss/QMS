using Microsoft.Xrm.Sdk;
using System;

namespace qms_pendingprocessing
{
    public class UpdatePendingProcessing : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity target))
                return;

            if (!target.Contains("qms_applicationstatus"))
                return;

            var status = target.GetAttributeValue<OptionSetValue>("qms_applicationstatus")?.Value;

            if (status == 6)
            {
                // Two Options (Yes/No)
                target["qms_ispendingprocessing"] = true;
            }
        }
    }
}