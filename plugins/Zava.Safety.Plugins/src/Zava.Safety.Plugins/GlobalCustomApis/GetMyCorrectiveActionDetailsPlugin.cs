namespace Zava.Safety.Plugins.GlobalCustomApis
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Context;
    using Vela.CustomApi;
    using Zava.Safety.Plugins.Services;

    /// <summary>
    /// zava_GetMyCorrectiveActionDetails (CA-004): the caller's Open corrective actions as a JSON array (at most 50,
    /// overdue first) and the base URL of their app records, for a Microsoft 365 Copilot tool. Reads as the caller
    /// (ctx.Service), the caller being ctx.UserId.
    /// </summary>
    public sealed class GetMyCorrectiveActionDetailsPlugin(string unsecureConfig, string secureConfig) : CustomApiBase(unsecureConfig, secureConfig)
    {
        /// <summary>The unique name of the Custom API.</summary>
        public const string UniqueName = "zava_GetMyCorrectiveActionDetails";

        /// <summary>Response property name.</summary>
        public const string ActionsJsonProperty = "ActionsJson";

        /// <summary>Response property name.</summary>
        public const string AppRecordBaseUrlProperty = "AppRecordBaseUrl";

        /// <summary>Response property name (the CA-003 count, same as zava_GetMyCorrectiveActions).</summary>
        public const string OpenCountProperty = GetMyCorrectiveActionsPlugin.OpenCountProperty;

        /// <summary>Response property name (the CA-003 count, same as zava_GetMyCorrectiveActions).</summary>
        public const string OverdueCountProperty = GetMyCorrectiveActionsPlugin.OverdueCountProperty;

        /// <summary>Response property name (the CA-003 next due date, same as zava_GetMyCorrectiveActions).</summary>
        public const string NextDueDateProperty = GetMyCorrectiveActionsPlugin.NextDueDateProperty;

        /// <summary>Response property name (the CA-003 Message, same as zava_GetMyCorrectiveActions).</summary>
        public const string MessageProperty = GetMyCorrectiveActionsPlugin.MessageProperty;

        /// <summary>The schema name of the environment variable read into AppRecordBaseUrl.</summary>
        public const string AppRecordBaseUrlVariable = "zava_AppRecordBaseUrl";

        /// <summary>The most actions ActionsJson lists.</summary>
        public const int MaxActions = 50;

        /// <inheritdoc />
        protected override void RegisterCustomApi()
        {
            RegisterCustomApi(UniqueName, Handle)
                .DisplayName("Get my corrective action details")
                .Description("Lists the user's Open corrective actions (site supervisor: their sites'; others: their own) as JSON, at most 50, overdue first: {id, title, description, observationId, observationTitle, siteName, dueDate, overdue, riskLevel}; the app record base URL; the counts; a Message when no access.")
                .AsAction()
                .AllowedCustomProcessingSteps(CustomApiAllowedCustomProcessingStepType.None)
                .ResponseParameter<string>(ActionsJsonProperty, "JSON array of the actions: dueDate yyyy-MM-dd or empty, overdue boolean, riskLevel label or empty.")
                .ResponseParameter<string>(AppRecordBaseUrlProperty, "Value of the environment variable zava_AppRecordBaseUrl, else its default value, else empty.")
                .ResponseParameter<int>(OpenCountProperty, "Number of Open corrective actions of the calling user (all, not only those listed).")
                .ResponseParameter<int>(OverdueCountProperty, "Number of those Open corrective actions whose due date is before today (UTC).")
                .ResponseParameter<string>(NextDueDateProperty, "Earliest due date of those Open actions that is today or later (UTC), as yyyy-MM-dd; else empty.")
                .ResponseParameter<string>(MessageProperty, "Empty, or why the list is empty: the user has no access to corrective actions.");
        }

        // CA-004: main operation, Sync, read only, every read as the caller (the environment variable too: not Vela's
        // GetEnvironmentVariable, which reads as SYSTEM). The access check and the scope are MyCorrectiveActionsService's,
        // shared with CA-003; the counts are summarized over all the actions in scope, before the cap.
        private void Handle(ILocalPluginContext ctx)
        {
            DateTime today = DateTime.UtcNow.Date;
            MyCorrectiveActionsResult result = ctx.GetRequiredService<IMyCorrectiveActionsService>().Load(ctx.UserId, today);

            ctx.SetOutputParameter(ActionsJsonProperty, ToJson(result.Actions.Take(MaxActions), today));
            ctx.SetOutputParameter(AppRecordBaseUrlProperty, ReadEnvironmentVariable(ctx.Service, AppRecordBaseUrlVariable));
            ctx.SetOutputParameter(OpenCountProperty, result.Summary.OpenCount);
            ctx.SetOutputParameter(OverdueCountProperty, result.Summary.OverdueCount);
            ctx.SetOutputParameter(NextDueDateProperty, result.Summary.NextDueDate);
            ctx.SetOutputParameter(MessageProperty, result.Message);
        }

        // The effective value of an environment variable: its active value when one is set, else its default, else "".
        private static string ReadEnvironmentVariable(IOrganizationService service, string schemaName)
        {
            var definitionQuery = new QueryExpression("environmentvariabledefinition")
            {
                ColumnSet = new ColumnSet("defaultvalue"),
                TopCount = 1,
            };
            definitionQuery.Criteria.AddCondition("schemaname", ConditionOperator.Equal, schemaName);
            Entity definition = service.RetrieveMultiple(definitionQuery).Entities.FirstOrDefault();
            if (definition == null)
            {
                return string.Empty;
            }

            var valueQuery = new QueryExpression("environmentvariablevalue")
            {
                ColumnSet = new ColumnSet("value"),
                TopCount = 1,
            };
            valueQuery.Criteria.AddCondition("environmentvariabledefinitionid", ConditionOperator.Equal, definition.Id);
            valueQuery.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0);
            string value = service.RetrieveMultiple(valueQuery).Entities.FirstOrDefault()?.GetAttributeValue<string>("value");

            return !string.IsNullOrEmpty(value) ? value : definition.GetAttributeValue<string>("defaultvalue") ?? string.Empty;
        }

        // A hand writer: no serializer dependency in the sandbox, and the key order and types are those of the contract.
        private static string ToJson(IEnumerable<MyCorrectiveAction> actions, DateTime todayUtc)
        {
            var json = new StringBuilder("[");
            bool first = true;
            foreach (MyCorrectiveAction a in actions)
            {
                json.Append(first ? "{" : ",{");
                first = false;
                Property(json, "id", a.Id.ToString(), true);
                Property(json, "title", a.Title);
                Property(json, "description", a.Description);
                Property(json, "observationId", a.ObservationId?.ToString());
                Property(json, "observationTitle", a.ObservationTitle);
                Property(json, "siteName", a.SiteName);
                Property(json, "dueDate", a.DueDate?.ToString(MyCorrectiveAction.DateFormat, CultureInfo.InvariantCulture));
                json.Append(",\"overdue\":").Append(a.IsOverdueOn(todayUtc) ? "true" : "false");
                Property(json, "riskLevel", a.RiskLevel.HasValue ? RiskLabels.Of(a.RiskLevel.Value) : null);
                json.Append('}');
            }

            return json.Append(']').ToString();
        }

        // A string property, "" when null.
        private static void Property(StringBuilder json, string name, string value, bool isFirst = false)
        {
            json.Append(isFirst ? "\"" : ",\"").Append(name).Append("\":\"");
            foreach (char c in value ?? string.Empty)
            {
                switch (c)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    default:
                        if (c < ' ' || c == '\u2028' || c == '\u2029')
                        {
                            json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            json.Append(c);
                        }

                        break;
                }
            }

            json.Append('"');
        }
    }
}
