namespace Zava.Safety.Plugins.zava_correctiveaction.Plugins
{
    using System;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Context;
    using Vela.Plugin;
    using Vela.Querying;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The rules of a corrective action, whoever saves it (Copilot, app, flow, zava_ConfirmTriage): CA-001 (its risk
    /// level is always the matrix level of its observation), CA-002 (its due date is never later than the matrix
    /// allows), CA-006 (Done needs a completion note and gets a completion date) and CA-007 (it always has a due date).
    /// OBS-005: its last Open action becoming Done closes a Triaged observation; no action is created on, reopened on or
    /// moved (Open) onto a Closed observation.
    /// </summary>
    public sealed partial class CorrectiveActionRulesPlugin(string unsecureConfig, string secureConfig) : EntityPluginBase<zava_correctiveaction>(unsecureConfig, secureConfig)
    {
        /// <inheritdoc />
        protected override void RegisterPluginSteps()
        {
            // The Create filter includes the name (the primary column every create sends), so CA-007 also runs on a
            // Web API, import or flow create that sends neither a due date nor an observation.
            RegisterStep().OnCreate()
                .PreOperation()
                .Sync()
                .FilterOn(e => e.zava_name, e => e.zava_risklevel, e => e.zava_duedate, e => e.zava_observation)
                .WithDescription("CA-001, CA-002, CA-007: recompute the risk level and check the due date of a corrective action on create.")
                .Handle(OnCreateEnforceRiskRules);

            RegisterStep().OnUpdate()
                .PreOperation()
                .Sync()
                .FilterOn(e => e.zava_risklevel, e => e.zava_duedate, e => e.zava_observation)
                .WithPreImage(e => e.zava_observation, e => e.zava_duedate, e => e.CreatedOn)
                .WithDescription("CA-001, CA-002, CA-007: recompute the risk level and check the due date of a corrective action on update.")
                .Handle(OnUpdateEnforceRiskRules);

            // CA-006 on create: a create that does not send the status gets the default, Open, so the status alone decides.
            // CA-006 steps rank 2, after the CA-001/CA-002/CA-007 steps (rank 1) on the same message and stage: a defined
            // order (neither reads what the other writes).
            RegisterStep().OnCreate()
                .PreOperation()
                .Sync()
                .WithExecutionOrder(2)
                .FilterOn(e => e.zava_status)
                .WithDescription("CA-006: a corrective action created Done needs a completion note; its completion date is stamped.")
                .Handle(OnCreateCheckDone);

            RegisterStep().OnUpdate()
                .PreOperation()
                .Sync()
                .WithExecutionOrder(2)
                .FilterOn(e => e.zava_status, e => e.zava_completionnote, e => e.zava_completedon)
                .WithPreImage(e => e.zava_status, e => e.zava_completionnote, e => e.zava_completedon)
                .WithDescription("CA-006: a corrective action set Done needs a completion note; its completion date is stamped.")
                .Handle(OnUpdateCheckDone);

            // OBS-005 guards rank 3, after CA-001/CA-002/CA-007 (rank 1) and CA-006 (rank 2) on the same message and stage.
            RegisterStep().OnCreate()
                .PreOperation()
                .Sync()
                .WithExecutionOrder(3)
                .FilterOn(e => e.zava_observation)
                .WithDescription("OBS-005: refuse a corrective action created on a Closed observation.")
                .Handle(OnCreateRefuseOnClosedObservation);

            RegisterStep().OnUpdate()
                .PreOperation()
                .Sync()
                .WithExecutionOrder(3)
                .FilterOn(e => e.zava_status, e => e.zava_observation)
                .WithPreImage(e => e.zava_status, e => e.zava_observation)
                .WithDescription("OBS-005: refuse to reopen a corrective action of a Closed observation, or to move an Open one onto it.")
                .Handle(OnUpdateRefuseOpenOnClosedObservation);

            // OBS-005 closing: PostOperation (the action's Done is saved, so it is no longer counted Open) and Sync (still
            // in the transaction: the observation closes with the action or not at all). It writes another record (the
            // observation), sending only its status, which no step of this class filters on: no recursion.
            RegisterStep().OnUpdate()
                .PostOperation()
                .Sync()
                .FilterOn(e => e.zava_status)
                .WithPreImage(e => e.zava_status)
                .WithPostImage(e => e.zava_status, e => e.zava_observation)
                .WithDescription("OBS-005: close a Triaged observation when its last Open corrective action becomes Done.")
                .Handle(OnUpdateCloseObservationWhenLastActionDone);
        }

        // OBS-005 closing. Runs when the saved action is Done and the stored one was not. The observation's status is read,
        // the Open actions counted and the closing update written in the SYSTEM context (ctx.SystemService), by design:
        // the user completing the action may have no write (nor read) access on the
        // observation, and may not read every action of it. Only a Triaged observation is closed: a Duplicate is never
        // touched, a New one stays New, a Closed one is not written again.
        private void OnUpdateCloseObservationWhenLastActionDone(OnUpdateCloseObservationWhenLastActionDoneContext ctx)
        {
            if (ctx.PostImage.zava_status != zava_correctiveaction.zava_statusOptionSet.Done
                || ctx.PreImage.zava_status == zava_correctiveaction.zava_statusOptionSet.Done)
            {
                ctx.Trace("Corrective action {0} did not become Done: observation not checked.", ctx.PrimaryEntityId);
                return;
            }

            EntityReference observation = ctx.PostImage.zava_observation;
            if (observation == null)
            {
                ctx.Trace("Corrective action {0} has no observation: nothing to close.", ctx.PrimaryEntityId);
                return;
            }

            zava_observation.zava_statusOptionSet? status = ObservationClosure.GetStatus(ctx.SystemService, observation.Id);
            if (status != zava_observation.zava_statusOptionSet.Triaged)
            {
                ctx.Trace("Observation {0} is {1}, not Triaged: left as is.", observation.Id, status?.ToString() ?? "(no status)");
                return;
            }

            int open = ObservationClosure.CountOpenActions(ctx.SystemService, observation.Id);
            if (open > 0)
            {
                ctx.Trace("Observation {0} still has {1} open corrective action(s): stays Triaged.", observation.Id, open);
                return;
            }

            ObservationClosure.Close(ctx.SystemService, observation.Id);
            ctx.Trace("Observation {0} closed: its last open corrective action {1} is Done.", observation.Id, ctx.PrimaryEntityId);
        }

        // OBS-005 on create: whatever the action's status. The observation's status is read as SYSTEM (only the status is
        // used), as in the closing step.
        private void OnCreateRefuseOnClosedObservation(OnCreateRefuseOnClosedObservationContext ctx)
        {
            EntityReference observation = ctx.Request.Target.zava_observation;
            if (observation == null)
            {
                ctx.Trace("Corrective action without observation: no closed observation to check.");
                return;
            }

            if (ObservationClosure.GetStatus(ctx.SystemService, observation.Id) == zava_observation.zava_statusOptionSet.Closed)
            {
                RefuseOnClosedObservation(ctx, ProjectMessages.CorrectiveActionOnClosedObservation);
            }

            ctx.Trace("Observation {0} is not Closed: the corrective action can be added.", observation.Id);
        }

        // OBS-005 on update: refused when the action the update leaves is Open on a Closed observation and the update
        // moved it there (observation changed, the move message wins) or reopened it (stored status not Open). A Done
        // action may be moved onto a Closed observation; an Open action of a Closed observation saved before the rule
        // keeps its other columns editable.
        private void OnUpdateRefuseOpenOnClosedObservation(OnUpdateRefuseOpenOnClosedObservationContext ctx)
        {
            zava_correctiveaction target = ctx.Request.Target;
            zava_correctiveaction.zava_statusOptionSet? status = target.Contains(e => e.zava_status) ? target.zava_status : ctx.PreImage.zava_status;
            EntityReference observation = target.Contains(e => e.zava_observation) ? target.zava_observation : ctx.PreImage.zava_observation;
            if (status != zava_correctiveaction.zava_statusOptionSet.Open || observation == null)
            {
                ctx.Trace("Corrective action {0} is not Open on an observation: not checked.", ctx.PrimaryEntityId);
                return;
            }

            bool moved = target.Contains(e => e.zava_observation) && ctx.PreImage.zava_observation?.Id != observation.Id;
            bool reopened = target.Contains(e => e.zava_status) && ctx.PreImage.zava_status != zava_correctiveaction.zava_statusOptionSet.Open;
            if (!moved && !reopened)
            {
                ctx.Trace("Corrective action {0} was neither moved nor reopened: not checked.", ctx.PrimaryEntityId);
                return;
            }

            if (ObservationClosure.GetStatus(ctx.SystemService, observation.Id) == zava_observation.zava_statusOptionSet.Closed)
            {
                RefuseOnClosedObservation(
                    ctx,
                    moved ? ProjectMessages.CorrectiveActionMoveOntoClosedObservation : ProjectMessages.CorrectiveActionReopenOnClosedObservation);
            }

            ctx.Trace("Observation {0} is not Closed: corrective action {1} can be Open on it.", observation.Id, ctx.PrimaryEntityId);
        }

        // OBS-005: traced "ZAVA-REJECT" before it leaves the plug-in.
        private static void RefuseOnClosedObservation(ILocalPluginContext ctx, string message)
        {
            InvalidPluginExecutionException rejection = Rejections.Refuse(message);
            Rejections.Trace(ctx, rejection);
            throw rejection;
        }

        // CA-006 on create. PreOperation Sync: the date is set on the Target (same write, no recursion).
        private void OnCreateCheckDone(OnCreateCheckDoneContext ctx)
        {
            zava_correctiveaction target = ctx.Request.Target;
            CheckDone(ctx, target, target.zava_status, target.zava_completionnote, target.zava_completedon);
        }

        // CA-006 on update: what the Target does not carry comes from the pre-image (a column sent empty is empty).
        private void OnUpdateCheckDone(OnUpdateCheckDoneContext ctx)
        {
            zava_correctiveaction target = ctx.Request.Target;
            var stored = ctx.PreImage;
            CheckDone(
                ctx,
                target,
                target.Contains(e => e.zava_status) ? target.zava_status : stored.zava_status,
                target.Contains(e => e.zava_completionnote) ? target.zava_completionnote : stored.zava_completionnote,
                target.Contains(e => e.zava_completedon) ? target.zava_completedon : stored.zava_completedon);
        }

        // CA-006: a resulting Done needs a note (not empty, not blank); without a completion date it gets the current UTC
        // date and time on the Target, so zava_CompleteCorrectiveAction, which sends its own, keeps it.
        private static void CheckDone(
            ILocalPluginContext ctx,
            zava_correctiveaction target,
            zava_correctiveaction.zava_statusOptionSet? status,
            string note,
            DateTime? completedOn)
        {
            if (status != zava_correctiveaction.zava_statusOptionSet.Done)
            {
                ctx.Trace("Corrective action {0} is not Done: completion not checked.", ctx.PrimaryEntityId);
                return;
            }

            if (string.IsNullOrWhiteSpace(note))
            {
                InvalidPluginExecutionException rejection = Rejections.Refuse(ProjectMessages.DoneNeedsCompletionNote);
                Rejections.Trace(ctx, rejection);
                throw rejection;
            }

            if (completedOn.HasValue)
            {
                ctx.Trace("Corrective action {0} is Done: completed on kept ({1:o}).", ctx.PrimaryEntityId, completedOn.Value);
                return;
            }

            target.zava_completedon = DateTime.UtcNow;
            ctx.Trace("Corrective action {0} is Done: completed on set to {1:o}.", ctx.PrimaryEntityId, target.zava_completedon.Value);
        }

        // CA-001, CA-002 on update. PreOperation Sync: the risk level is set on the Target (same write, no recursion) and a
        // refusal rolls back. What the Target does not carry comes from the pre-image; the window starts at created-on.
        // CA-007: an update that sends the due date empty is refused; one that does not send it is not checked, so an
        // action saved before CA-007 without due date can still be completed.
        private void OnUpdateEnforceRiskRules(OnUpdateEnforceRiskRulesContext ctx)
        {
            zava_correctiveaction target = ctx.Request.Target;
            if (target.Contains(e => e.zava_duedate) && target.zava_duedate == null)
            {
                RefuseWithoutDueDate(ctx);
            }

            EntityReference observation = target.Contains(e => e.zava_observation) ? target.zava_observation : ctx.PreImage.zava_observation;
            DateTime? dueDate = target.Contains(e => e.zava_duedate) ? target.zava_duedate : ctx.PreImage.zava_duedate;
            DateTime windowStart = (ctx.PreImage.CreatedOn ?? DateTime.UtcNow).Date;

            EnforceRiskRules(ctx, target, observation, dueDate, windowStart);
        }

        // CA-001, CA-002 on create. PreOperation Sync, as on update; the window starts today (UTC). CA-007: a create
        // without due date is refused first, observation or not.
        private void OnCreateEnforceRiskRules(OnCreateEnforceRiskRulesContext ctx)
        {
            zava_correctiveaction target = ctx.Request.Target;
            if (target.zava_duedate == null)
            {
                RefuseWithoutDueDate(ctx);
            }

            EnforceRiskRules(ctx, target, target.zava_observation, target.zava_duedate, DateTime.UtcNow.Date);
        }

        // CA-007: traced "ZAVA-REJECT" before it leaves the plug-in.
        private static void RefuseWithoutDueDate(ILocalPluginContext ctx)
        {
            InvalidPluginExecutionException rejection = Rejections.Refuse(ProjectMessages.CorrectiveActionNeedsDueDate);
            Rejections.Trace(ctx, rejection);
            throw rejection;
        }

        // The rule both steps share. Every refusal (this class's or RiskMatrixService's) is traced "ZAVA-REJECT" here
        // before it leaves the plug-in.
        private static void EnforceRiskRules(
            ILocalPluginContext ctx,
            zava_correctiveaction target,
            EntityReference observationRef,
            DateTime? dueDate,
            DateTime windowStart)
        {
            try
            {
                RecomputeAndCheck(ctx, target, observationRef, dueDate, windowStart);
            }
            catch (InvalidPluginExecutionException rejection)
            {
                Rejections.Trace(ctx, rejection);
                throw;
            }
        }

        // Recompute the risk level (CA-001), then check the due date (CA-002).
        private static void RecomputeAndCheck(
            ILocalPluginContext ctx,
            zava_correctiveaction target,
            EntityReference observationRef,
            DateTime? dueDate,
            DateTime windowStart)
        {
            if (observationRef == null)
            {
                ctx.Trace("Corrective action without observation: no risk level to recompute, no due date to check.");
                return;
            }

            zava_observation observation = ctx.Service.Retrieve<zava_observation>(
                observationRef.Id, o => o.zava_severity, o => o.zava_likelihood);
            if (observation.zava_severity == null || observation.zava_likelihood == null)
            {
                ctx.Trace("Observation {0} has no severity or likelihood yet: risk level and due date left as sent.", observationRef.Id);
                return;
            }

            RiskResult risk = ctx.GetRequiredService<IRiskMatrixService>()
                .GetRisk(observation.zava_severity.Value, observation.zava_likelihood.Value);
            target.zava_risklevel = risk.Level;

            DateTime latest = windowStart.AddDays(risk.DueDays);
            if (dueDate.HasValue && dueDate.Value.Date > latest)
            {
                throw Rejections.Refuse(ProjectMessages.DueDateTooLate, dueDate.Value.Date, latest, risk.Level, risk.DueDays);
            }
        }
    }
}
