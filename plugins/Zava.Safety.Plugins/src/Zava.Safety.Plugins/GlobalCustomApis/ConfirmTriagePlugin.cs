namespace Zava.Safety.Plugins.GlobalCustomApis
{
    using System;
    using System.Collections.Generic;
    using Microsoft.Crm.Sdk.Messages;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Context;
    using Vela.CustomApi;
    using Vela.Querying;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// zava_ConfirmTriage (OBS-001): confirms the triage of a New observation, either as a duplicate of another
    /// observation or by computing its risk and creating its corrective action. OBS-006: a Good practice is refused.
    /// </summary>
    public sealed class ConfirmTriagePlugin(string unsecureConfig, string secureConfig) : CustomApiBase(unsecureConfig, secureConfig)
    {
        /// <summary>The unique name of the Custom API.</summary>
        public const string UniqueName = "zava_ConfirmTriage";

        /// <summary>Request parameter names.</summary>
        public const string ObservationIdParameter = "ObservationId";

        /// <summary>Request parameter name.</summary>
        public const string SeverityParameter = "Severity";

        /// <summary>Request parameter name.</summary>
        public const string LikelihoodParameter = "Likelihood";

        /// <summary>Request parameter name.</summary>
        public const string ActionTitleParameter = "ActionTitle";

        /// <summary>Request parameter name.</summary>
        public const string ActionDescriptionParameter = "ActionDescription";

        /// <summary>Request parameter name.</summary>
        public const string DuplicateOfIdParameter = "DuplicateOfId";

        /// <summary>Request parameter name.</summary>
        public const string AreaIdParameter = "AreaId";

        /// <summary>Request parameter name.</summary>
        public const string EquipmentParameter = "Equipment";

        /// <summary>Response property name.</summary>
        public const string CorrectiveActionIdProperty = "CorrectiveActionId";

        /// <summary>Response property name.</summary>
        public const string RiskLevelProperty = "RiskLevel";

        /// <summary>Response property name.</summary>
        public const string DueDateProperty = "DueDate";

        /// <summary>Response property name.</summary>
        public const string StatusProperty = "Status";

        /// <inheritdoc />
        protected override void RegisterCustomApi()
        {
            RegisterCustomApi(UniqueName, Handle)
                .DisplayName("Confirm triage")
                .Description("Confirms the triage of a New observation: marks it as a duplicate, or (with an area, an equipment, a type, an event date and a description) computes its risk from the matrix, marks it Triaged and creates its corrective action, shared with the site team.")
                .AsAction()
                .RequestParameter<string>(ObservationIdParameter, optional: false, "Id (GUID) of the zava_observation to confirm. It must have the status New.")
                .RequestParameter<int>(SeverityParameter, optional: false, "Severity, 1 to 5. Ignored when DuplicateOfId is set.")
                .RequestParameter<int>(LikelihoodParameter, optional: false, "Likelihood, 1 to 5. Ignored when DuplicateOfId is set.")
                .RequestParameter<string>(ActionTitleParameter, optional: false, "Name of the corrective action to create.")
                .RequestParameter<string>(ActionDescriptionParameter, optional: true, "Description of the corrective action to create.")
                .RequestParameter<string>(DuplicateOfIdParameter, optional: true, "Id (GUID) of the observation this one duplicates. When set, no corrective action is created.")
                .RequestParameter<string>(AreaIdParameter, optional: true, "Id (GUID) of the area to set on the observation with the triage. It must be an area of the observation's site. Required for a triage when the observation has no area. Ignored when DuplicateOfId is set.")
                .RequestParameter<string>(EquipmentParameter, optional: true, "Equipment label to set with the triage (e.g. Ladder). Required when the observation has none.")
                .ResponseParameter<string>(CorrectiveActionIdProperty, "Id (GUID) of the corrective action created. Unset for a duplicate.")
                .ResponseParameter<string>(RiskLevelProperty, "Risk level: Low, Medium, High or Critical. Unset for a duplicate.")
                .ResponseParameter<DateTime>(DueDateProperty, "Due date of the corrective action. Unset for a duplicate.")
                .ResponseParameter<string>(StatusProperty, "New status of the observation: Triaged or Duplicate.");
        }

        // OBS-001: main operation, Sync, inside the transaction, so any refusal rolls back every write. Every refusal
        // (this class's or RiskMatrixService's) is traced "ZAVA-REJECT" here before it leaves the plug-in.
        private void Handle(ILocalPluginContext ctx)
        {
            try
            {
                Confirm(ctx);
            }
            catch (InvalidPluginExecutionException rejection)
            {
                Rejections.Trace(ctx, rejection);
                throw;
            }
        }

        // Everything is validated before the first write; reads and writes run as the caller (ctx.Service).
        private static void Confirm(ILocalPluginContext ctx)
        {
            Guid observationId = Rejections.ParseGuid(ctx.GetInputParameter<string>(ObservationIdParameter), ObservationIdParameter);
            zava_observation observation = FindObservation(ctx, observationId)
                ?? throw Rejections.Refuse(ProjectMessages.ObservationNotFound, observationId);

            // OBS-006: a Good practice is never triaged nor marked duplicate; it is closed once acknowledged (OBS-005
            // allows New to Closed without open action). Checked first, before the status, so it is the message whatever
            // the branch and the status, and before any write.
            if (observation.zava_type == zava_observation.zava_typeOptionSet.Goodpractice)
            {
                throw Rejections.Refuse(ProjectMessages.GoodPracticeNotTriaged);
            }

            // Only a New observation can be confirmed: a repeated call (e.g. a Copilot retry) is refused, not replayed.
            if (observation.zava_status == null)
            {
                throw Rejections.Refuse(ProjectMessages.ObservationHasNoStatus);
            }

            if (observation.zava_status != zava_observation.zava_statusOptionSet.New)
            {
                throw Rejections.Refuse(ProjectMessages.ObservationAlreadyProcessed, observation.zava_status.Value);
            }

            string duplicateOfInput = ctx.GetInputParameter<string>(DuplicateOfIdParameter);
            if (!string.IsNullOrWhiteSpace(duplicateOfInput))
            {
                MarkDuplicate(ctx, observationId, Rejections.ParseGuid(duplicateOfInput, DuplicateOfIdParameter));
                return;
            }

            EntityReference area = ResolveArea(ctx, observation, ctx.GetInputParameter<string>(AreaIdParameter));

            zava_observation.zava_equipmentOptionSet? equipment = ResolveEquipment(ctx.GetInputParameter<string>(EquipmentParameter));

            // OBS-001/C14: a triage needs an area, the observation's own or AreaId, so the chat path refuses what the
            // triage card blocks. The duplicate branch above needs none.
            if (area == null && observation.zava_area == null)
            {
                throw Rejections.Refuse(ProjectMessages.ObservationHasNoArea);
            }

            // OBS-001/C19: an equipment too, the observation's own or the Equipment input (the duplicate rule compares it).
            if (equipment == null && observation.zava_equipment == null)
            {
                throw Rejections.Refuse(ProjectMessages.ObservationHasNoEquipment);
            }

            // OBS-001/C21: the report fields OBS-004 requires of a Triaged observation, refused here with a message about
            // the triage, before any write, rather than by OBS-004 on the update.
            IReadOnlyList<string> missing = ObservationFields.MissingReportFields(observation);
            if (missing.Count > 0)
            {
                throw Rejections.Refuse(ProjectMessages.ObservationIncompleteForTriage, ObservationFields.Join(missing));
            }

            Triage(ctx, observation, area, equipment);
        }

        // OBS-001 AreaId (triage branch only): checked before the first write, read as the caller. Null when not set.
        private static EntityReference ResolveArea(ILocalPluginContext ctx, zava_observation observation, string areaInput)
        {
            if (string.IsNullOrWhiteSpace(areaInput))
            {
                return null;
            }

            Guid areaId = Rejections.ParseGuid(areaInput, AreaIdParameter);
            zava_area area = Query.For<zava_area>()
                .Select(a => a.zava_site, a => a.statecode)
                .Where(a => a.zava_areaId, ConditionOperator.Equal, areaId)
                .FirstOrDefault(ctx.Service)
                ?? throw Rejections.Refuse(ProjectMessages.AreaNotFound, areaId);

            if (area.statecode == zava_area.statecodeOptionSet.Inactive)
            {
                throw Rejections.Refuse(ProjectMessages.AreaInactive, areaId);
            }

            if (area.zava_site == null || observation.zava_site == null || area.zava_site.Id != observation.zava_site.Id)
            {
                throw Rejections.Refuse(ProjectMessages.AreaOfAnotherSite, areaId);
            }

            return new EntityReference(zava_area.EntityLogicalNameValue, areaId);
        }

        // OBS-001 Equipment (triage branch only): a choice label of zava_equipment, checked before the first write. Null
        // when not set (missing, empty or blank).
        private static zava_observation.zava_equipmentOptionSet? ResolveEquipment(string equipmentInput)
        {
            if (string.IsNullOrWhiteSpace(equipmentInput))
            {
                return null;
            }

            return ObservationFields.ParseEquipment(equipmentInput)
                ?? throw Rejections.Refuse(ProjectMessages.EquipmentUnknown, equipmentInput, ObservationFields.EquipmentLabelList);
        }

        // Duplicate branch: Severity and Likelihood are ignored; no corrective action, only Status is returned.
        private static void MarkDuplicate(ILocalPluginContext ctx, Guid observationId, Guid duplicateOfId)
        {
            if (duplicateOfId == observationId)
            {
                throw Rejections.Refuse(ProjectMessages.DuplicateOfItself);
            }

            if (FindObservation(ctx, duplicateOfId) == null)
            {
                throw Rejections.Refuse(ProjectMessages.DuplicateOfNotFound, duplicateOfId);
            }

            ctx.Service.Update(new zava_observation
            {
                Id = observationId,
                zava_status = zava_observation.zava_statusOptionSet.Duplicate,
                zava_duplicateof = new EntityReference(zava_observation.EntityLogicalNameValue, duplicateOfId),
            });

            ctx.SetOutputParameter(StatusProperty, nameof(zava_observation.zava_statusOptionSet.Duplicate));
        }

        // Triage branch: the observation is updated BEFORE the action is created, so CorrectiveActionRulesPlugin (CA-001,
        // CA-002), which fires on that create, reads the new severity and likelihood and agrees with this result. The
        // observation update fires the OBS-003 step of AnonymousObservationPlugin, which sets the same matrix level on it,
        // and its OBS-004 step, which finds every field a Triaged observation needs (checked above, before any write).
        // The action is then shared with the site owner team (OBS-001, zava-corrective-action-scope), in the same
        // transaction and as the caller: a failed share fails the call and rolls the triage back.
        private static void Triage(ILocalPluginContext ctx, zava_observation observation, EntityReference area, zava_observation.zava_equipmentOptionSet? equipment)
        {
            Guid observationId = observation.Id;
            int severity = ctx.GetInputParameter<int>(SeverityParameter);
            int likelihood = ctx.GetInputParameter<int>(LikelihoodParameter);
            var risk = ctx.GetRequiredService<IRiskMatrixService>();
            RiskResult result = risk.GetRisk(severity, likelihood);
            EntityReference hseLead = risk.GetSiteHseLead(observationId);

            // Found before the first write (refused when the site has not exactly one owner team). GetSiteHseLead has
            // refused an observation without site.
            EntityReference siteTeam = ctx.GetRequiredService<ISiteOwnerTeamService>().GetOwnerTeam(
                observation.zava_site, ProjectMessages.TriageSiteOwnerTeamMissing, ProjectMessages.TriageSiteOwnerTeamAmbiguous);
            DateTime dueDate = DateTime.UtcNow.Date.AddDays(result.DueDays);

            var update = new zava_observation
            {
                Id = observationId,
                zava_severity = severity,
                zava_likelihood = likelihood,
                zava_risklevel = result.Level,
                zava_status = zava_observation.zava_statusOptionSet.Triaged,
            };
            if (area != null)
            {
                update.zava_area = area;
            }

            if (equipment != null)
            {
                update.zava_equipment = equipment;
            }

            ctx.Service.Update(update);

            Guid actionId = ctx.Service.Create(new zava_correctiveaction
            {
                zava_name = ctx.GetInputParameter<string>(ActionTitleParameter),
                zava_description = ctx.GetInputParameter<string>(ActionDescriptionParameter),
                zava_observation = new EntityReference(zava_observation.EntityLogicalNameValue, observationId),
                zava_risklevel = result.Level,
                zava_duedate = dueDate,
                zava_status = zava_correctiveaction.zava_statusOptionSet.Open,
                OwnerId = hseLead,
            });

            ctx.Service.Execute(new GrantAccessRequest
            {
                Target = new EntityReference(zava_correctiveaction.EntityLogicalNameValue, actionId),
                PrincipalAccess = new PrincipalAccess
                {
                    Principal = siteTeam,
                    AccessMask = AccessRights.ReadAccess | AccessRights.WriteAccess,
                },
            });

            ctx.SetOutputParameter(CorrectiveActionIdProperty, actionId.ToString());
            ctx.SetOutputParameter(RiskLevelProperty, RiskLabels.Of(result.Level));
            ctx.SetOutputParameter(DueDateProperty, dueDate);
            ctx.SetOutputParameter(StatusProperty, nameof(zava_observation.zava_statusOptionSet.Triaged));
        }

        private static zava_observation FindObservation(ILocalPluginContext ctx, Guid id) =>
            Query.For<zava_observation>()
                .Select(
                    o => o.zava_status,
                    o => o.zava_site,
                    o => o.zava_area,
                    o => o.zava_equipment,
                    o => o.zava_type,
                    o => o.zava_eventdatetime,
                    o => o.zava_description)
                .Where(o => o.zava_observationId, ConditionOperator.Equal, id)
                .FirstOrDefault(ctx.Service);
    }
}
