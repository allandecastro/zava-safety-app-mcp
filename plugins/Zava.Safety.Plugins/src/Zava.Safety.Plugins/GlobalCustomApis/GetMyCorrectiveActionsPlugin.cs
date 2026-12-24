namespace Zava.Safety.Plugins.GlobalCustomApis
{
    using System;
    using Vela.Context;
    using Vela.CustomApi;
    using Zava.Safety.Plugins.Services;

    /// <summary>
    /// zava_GetMyCorrectiveActions (CA-003): the counts of the caller's Open corrective actions and their next due date not yet
    /// overdue, for a Microsoft 365 Copilot tool. Reads as the caller (ctx.Service), the caller being ctx.UserId.
    /// </summary>
    public sealed class GetMyCorrectiveActionsPlugin(string unsecureConfig, string secureConfig) : CustomApiBase(unsecureConfig, secureConfig)
    {
        /// <summary>The unique name of the Custom API.</summary>
        public const string UniqueName = "zava_GetMyCorrectiveActions";

        /// <summary>Response property name.</summary>
        public const string OpenCountProperty = "OpenCount";

        /// <summary>Response property name.</summary>
        public const string OverdueCountProperty = "OverdueCount";

        /// <summary>Response property name.</summary>
        public const string NextDueDateProperty = "NextDueDate";

        /// <summary>Response property name: "" normally, the reason when the caller has no access (CA-003).</summary>
        public const string MessageProperty = "Message";

        /// <inheritdoc />
        protected override void RegisterCustomApi()
        {
            RegisterCustomApi(UniqueName, Handle)
                .DisplayName("Get my corrective actions")
                .Description("Counts the calling user's Open corrective actions (a site supervisor: those of their sites; anyone else: those they own): how many are open, how many are overdue (due date before today, UTC), and the next due date not yet overdue. Without access to corrective actions: zero counts and a Message.")
                .AsAction()
                .AllowedCustomProcessingSteps(CustomApiAllowedCustomProcessingStepType.None)
                .ResponseParameter<int>(OpenCountProperty, "Number of Open corrective actions of the calling user.")
                .ResponseParameter<int>(OverdueCountProperty, "Number of those Open corrective actions whose due date is before today (UTC).")
                .ResponseParameter<string>(NextDueDateProperty, "Earliest due date of those Open actions that is today or later (UTC), as yyyy-MM-dd; else empty.")
                .ResponseParameter<string>(MessageProperty, "Empty, or why the counts are zero: the user has no access to corrective actions.");
        }

        // CA-003: main operation, Sync, read only. The caller is ctx.UserId, the user ctx.Service runs as (in a Copilot
        // call, the initiating user); the access check and the scope are MyCorrectiveActionsService's.
        private void Handle(ILocalPluginContext ctx)
        {
            MyCorrectiveActionsResult result = ctx.GetRequiredService<IMyCorrectiveActionsService>().Load(ctx.UserId, DateTime.UtcNow.Date);

            ctx.SetOutputParameter(OpenCountProperty, result.Summary.OpenCount);
            ctx.SetOutputParameter(OverdueCountProperty, result.Summary.OverdueCount);
            ctx.SetOutputParameter(NextDueDateProperty, result.Summary.NextDueDate);
            ctx.SetOutputParameter(MessageProperty, result.Message);
        }
    }
}
