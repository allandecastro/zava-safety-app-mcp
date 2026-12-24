namespace Zava.Safety.Plugins.zava_observation.Plugins
{
    using System.Collections.Generic;
    using Microsoft.Xrm.Sdk;
    using Vela.Context;
    using Vela.Plugin;
    using Vela.Querying;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The steps on zava_observation (one plug-in class per table; the class keeps the name of its first rule).
    /// OBS-002: an observation created anonymously goes to the owner team of its site (SITE-002), so it never stays
    /// owned by its reporter. OBS-003: an observation's risk level always follows its severity and likelihood (the risk
    /// matrix, RMX-001), whoever saves it (app, Copilot, Web API, flow, zava_ConfirmTriage), as CA-001 does for a
    /// corrective action. OBS-004: an observation can be Triaged only with every field a triage needs, whoever saves it.
    /// OBS-005: an observation can be set to Closed only when it has no Open corrective action, whoever saves it.
    /// </summary>
    public sealed partial class AnonymousObservationPlugin(string unsecureConfig, string secureConfig) : EntityPluginBase<zava_observation>(unsecureConfig, secureConfig)
    {
        /// <inheritdoc />
        protected override void RegisterPluginSteps()
        {
            RegisterStep().OnCreate()
                .PostOperation()
                .Sync()
                .FilterOn(e => e.zava_anonymous)
                .WithPostImage(e => e.OwnerId)
                .WithDescription("OBS-002: assign an anonymous observation to the owner team of its site.")
                .Handle(OnAnonymousObservationAssignToSiteTeam);

            RegisterStep().OnCreate()
                .PreOperation()
                .Sync()
                .FilterOn(e => e.zava_severity, e => e.zava_likelihood, e => e.zava_risklevel)
                .WithDescription("OBS-003: recompute the risk level of an observation from its severity and likelihood on create.")
                .Handle(OnCreateRecomputeRiskLevel);

            RegisterStep().OnUpdate()
                .PreOperation()
                .Sync()
                .FilterOn(e => e.zava_severity, e => e.zava_likelihood, e => e.zava_risklevel)
                .WithPreImage(e => e.zava_severity, e => e.zava_likelihood)
                .WithDescription("OBS-003: recompute the risk level of an observation from its severity and likelihood on update.")
                .Handle(OnUpdateRecomputeRiskLevel);

            // OBS-004 runs on Update only: intake stays lenient (by design), so no Create step. Rank 2,
            // after OBS-003 (rank 1) on the same message and stage: a defined order (neither reads what the other writes).
            RegisterStep().OnUpdate()
                .PreOperation()
                .Sync()
                .WithExecutionOrder(2)
                .FilterOn(
                    e => e.zava_status,
                    e => e.zava_severity,
                    e => e.zava_likelihood,
                    e => e.zava_area,
                    e => e.zava_equipment,
                    e => e.zava_type,
                    e => e.zava_eventdatetime,
                    e => e.zava_description)
                .WithPreImage(
                    e => e.zava_status,
                    e => e.zava_severity,
                    e => e.zava_likelihood,
                    e => e.zava_area,
                    e => e.zava_equipment,
                    e => e.zava_type,
                    e => e.zava_eventdatetime,
                    e => e.zava_description)
                .WithDescription("OBS-004: refuse a Triaged observation without severity, likelihood, area, equipment, type, event date or description.")
                .Handle(OnUpdateCheckTriagedFields);

            // OBS-005 on Update only: an observation created Closed has no corrective action yet. Rank 3, after OBS-003
            // (rank 1) and OBS-004 (rank 2) on the same message and stage: a defined order (none reads what another writes).
            RegisterStep().OnUpdate()
                .PreOperation()
                .Sync()
                .WithExecutionOrder(3)
                .FilterOn(e => e.zava_status)
                .WithPreImage(e => e.zava_status)
                .WithDescription("OBS-005: refuse to set an observation to Closed while it has Open corrective actions.")
                .Handle(OnUpdateCheckNoOpenActionsBeforeClosed);
        }

        // OBS-005. PreOperation Sync: a refusal rolls the whole operation back (app, Web API, import, flow). Only a
        // transition to Closed is checked (the stored status is not Closed). The Open actions are counted in the SYSTEM
        // context (ctx.SystemService, by design): a caller who cannot read every action must
        // not close past one; only the count reaches the message. The SYSTEM closing update of OBS-005 (when the last
        // action becomes Done, CorrectiveActionRulesPlugin) passes here, as it finds no Open action. Nothing is written.
        private void OnUpdateCheckNoOpenActionsBeforeClosed(OnUpdateCheckNoOpenActionsBeforeClosedContext ctx)
        {
            if (ctx.Request.Target.zava_status != zava_observation.zava_statusOptionSet.Closed)
            {
                ctx.Trace("Observation {0} is not set to Closed: open corrective actions not counted.", ctx.PrimaryEntityId);
                return;
            }

            if (ctx.PreImage.zava_status == zava_observation.zava_statusOptionSet.Closed)
            {
                ctx.Trace("Observation {0} is already Closed: open corrective actions not counted.", ctx.PrimaryEntityId);
                return;
            }

            int open = ObservationClosure.CountOpenActions(ctx.SystemService, ctx.PrimaryEntityId);
            if (open > 0)
            {
                InvalidPluginExecutionException rejection = Rejections.Refuse(ProjectMessages.ObservationHasOpenActions, open);
                Rejections.Trace(ctx, rejection);
                throw rejection;
            }

            ctx.Trace("Observation {0} has no open corrective action: it can be closed.", ctx.PrimaryEntityId);
        }

        // OBS-004. PreOperation Sync: a refusal rolls the whole operation back (app, import, flow, Web API, and
        // zava_ConfirmTriage, which checks the same fields first). The record checked is the one the update leaves: the
        // Target over the pre-image. Only a resulting status Triaged is checked; nothing is written.
        private void OnUpdateCheckTriagedFields(OnUpdateCheckTriagedFieldsContext ctx)
        {
            var stored = new zava_observation
            {
                zava_status = ctx.PreImage.zava_status,
                zava_severity = ctx.PreImage.zava_severity,
                zava_likelihood = ctx.PreImage.zava_likelihood,
                zava_area = ctx.PreImage.zava_area,
                zava_equipment = ctx.PreImage.zava_equipment,
                zava_type = ctx.PreImage.zava_type,
                zava_eventdatetime = ctx.PreImage.zava_eventdatetime,
                zava_description = ctx.PreImage.zava_description,
            };
            zava_observation result = ObservationFields.Merge(ctx.Request.Target, stored);
            if (result.zava_status != zava_observation.zava_statusOptionSet.Triaged)
            {
                ctx.Trace("Observation {0} is not Triaged: triage fields not checked.", ctx.PrimaryEntityId);
                return;
            }

            IReadOnlyList<string> missing = ObservationFields.MissingForTriaged(result);
            if (missing.Count > 0)
            {
                InvalidPluginExecutionException rejection = Rejections.Refuse(ProjectMessages.TriagedNeedsFields, ObservationFields.Join(missing));
                Rejections.Trace(ctx, rejection);
                throw rejection;
            }

            ctx.Trace("Observation {0} is Triaged with every triage field.", ctx.PrimaryEntityId);
        }

        // OBS-003 on update. PreOperation Sync: the risk level is set on the Target (same write, no recursion) and a
        // refusal rolls back. A value the Target carries (null included: cleared) wins over the stored one, read from
        // the pre-image, so an update that sends only zava_risklevel is still recomputed.
        private void OnUpdateRecomputeRiskLevel(OnUpdateRecomputeRiskLevelContext ctx)
        {
            zava_observation target = ctx.Request.Target;
            int? severity = target.Contains(e => e.zava_severity) ? target.zava_severity : ctx.PreImage.zava_severity;
            int? likelihood = target.Contains(e => e.zava_likelihood) ? target.zava_likelihood : ctx.PreImage.zava_likelihood;

            RecomputeRiskLevel(ctx, target, ctx.PrimaryEntityId.ToString(), severity, likelihood);
        }

        // OBS-003 on create. PreOperation Sync, as on update; the pair comes from the Target only.
        private void OnCreateRecomputeRiskLevel(OnCreateRecomputeRiskLevelContext ctx)
        {
            zava_observation target = ctx.Request.Target;

            // No id yet on a PreOperation Create: the trace names the observation by its title.
            RecomputeRiskLevel(ctx, target, $"(new) '{target.zava_name}'", target.zava_severity, target.zava_likelihood);
        }

        // OBS-003, shared by both steps. The matrix is read as SYSTEM (ISystemRiskMatrixReader, HSE lead decision): a
        // field worker has no Read on zava_riskmatrix; only the pair's level is written, on the Target, as the caller.
        // Every refusal (RiskMatrixService's: a value outside 1 to 5, no matrix row) is traced "ZAVA-REJECT" here before
        // it leaves the plug-in, as in CorrectiveActionRulesPlugin.
        private static void RecomputeRiskLevel(ILocalPluginContext ctx, zava_observation target, string label, int? severity, int? likelihood)
        {
            if (severity == null || likelihood == null)
            {
                ctx.Trace("Observation {0} has no severity or likelihood: risk level left as sent.", label);
                return;
            }

            try
            {
                RiskResult risk = ctx.GetRequiredService<ISystemRiskMatrixReader>().GetRisk(severity.Value, likelihood.Value);
                Zava_risklevel? sent = target.Contains(e => e.zava_risklevel) ? target.zava_risklevel : null;
                target.zava_risklevel = risk.Level;
                ctx.Trace(
                    "Observation {0}: severity {1}, likelihood {2}; risk level sent {3}, set to {4}.",
                    label,
                    severity.Value,
                    likelihood.Value,
                    sent?.ToString() ?? "(none)",
                    risk.Level);
            }
            catch (InvalidPluginExecutionException rejection)
            {
                Rejections.Trace(ctx, rejection);
                throw;
            }
        }

        // OBS-002. PostOperation Sync, by decision of the user: the owner is changed after the create, as SYSTEM, because
        // the reporter has no Assign privilege; still in the transaction, so a refusal rolls the create back (fail
        // closed). The write sends OwnerId only: our steps on zava_observation Update (OBS-003 and OBS-004, in this class)
        // filter on other columns, and no step of ours runs on Assign, so it re-fires nothing (OBS-003/C12).
        private void OnAnonymousObservationAssignToSiteTeam(OnAnonymousObservationAssignToSiteTeamContext ctx)
        {
            zava_observation target = ctx.Request.Target;
            if (target.zava_anonymous != true)
            {
                ctx.Trace("Observation {0} is not anonymous: owner left as is.", ctx.PrimaryEntityId);
                return;
            }

            try
            {
                AssignToSiteTeam(ctx, target);
            }
            catch (InvalidPluginExecutionException rejection)
            {
                Rejections.Trace(ctx, rejection);
                throw;
            }
        }

        private static void AssignToSiteTeam(OnAnonymousObservationAssignToSiteTeamContext ctx, zava_observation target)
        {
            if (target.zava_site == null)
            {
                throw Rejections.Refuse(ProjectMessages.AnonymousObservationHasNoSite);
            }

            EntityReference team = ctx.GetRequiredService<ISiteOwnerTeamService>().GetOwnerTeam(target.zava_site);

            EntityReference owner = ctx.PostImage.OwnerId;
            if (owner != null && owner.LogicalName == team.LogicalName && owner.Id == team.Id)
            {
                ctx.Trace("Anonymous observation {0} is already owned by its site team {1}.", ctx.PrimaryEntityId, team.Id);
                return;
            }

            ctx.SystemService.Update(new zava_observation { Id = ctx.PrimaryEntityId, OwnerId = team });
            ctx.Trace("Anonymous observation {0} assigned to its site team {1}.", ctx.PrimaryEntityId, team.Id);
        }
    }
}
