namespace Zava.Safety.Plugins.GlobalCustomApis
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Context;
    using Vela.CustomApi;
    using Vela.Querying;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// zava_CompleteCorrectiveAction (CA-005): marks an Open corrective action Done with a completion note, for a
    /// Microsoft 365 Copilot tool. Reads and writes as the caller (ctx.Service); only the observation's status, for
    /// ObservationClosed (OBS-005), is read in the SYSTEM context.
    /// </summary>
    public sealed class CompleteCorrectiveActionPlugin(string unsecureConfig, string secureConfig) : CustomApiBase(unsecureConfig, secureConfig)
    {
        /// <summary>The unique name of the Custom API.</summary>
        public const string UniqueName = "zava_CompleteCorrectiveAction";

        /// <summary>Request parameter name.</summary>
        public const string CorrectiveActionIdParameter = "CorrectiveActionId";

        /// <summary>Request parameter name.</summary>
        public const string CompletionNoteParameter = "CompletionNote";

        /// <summary>Response property name.</summary>
        public const string StatusProperty = "Status";

        /// <summary>Response property name.</summary>
        public const string CompletedOnProperty = "CompletedOn";

        /// <summary>Response property name (OBS-005): true only when this completion closed the action's observation.</summary>
        public const string ObservationClosedProperty = "ObservationClosed";

        /// <summary>The longest completion note, once trimmed (the zava_completionnote column holds 2000 characters).</summary>
        public const int MaxNoteLength = 2000;

        // The logical name of a user owner (no early-bound systemuser model in this project).
        private const string SystemUserLogicalName = "systemuser";

        /// <inheritdoc />
        protected override void RegisterCustomApi()
        {
            RegisterCustomApi(UniqueName, Handle)
                .DisplayName("Complete corrective action")
                .Description("Marks an Open corrective action Done, with a completion note and the completion date and time (UTC). Only its owner or a site supervisor of its site can complete it. Refused when the id is invalid, the action is not found, not readable or not Open, or the note is empty or over 2000 characters.")
                .AsAction()
                .AllowedCustomProcessingSteps(CustomApiAllowedCustomProcessingStepType.None)
                .RequestParameter<string>(CorrectiveActionIdParameter, optional: false, "Id (GUID) of the zava_correctiveaction to complete. It must have the status Open.")
                .RequestParameter<string>(CompletionNoteParameter, optional: false, "What was done to close the action. Required, at most 2000 characters; leading and trailing spaces are removed.")
                .ResponseParameter<string>(StatusProperty, "New status of the corrective action: Done.")
                .ResponseParameter<DateTime>(CompletedOnProperty, "Date and time (UTC) the action was completed, as written on it.")
                .ResponseParameter<bool>(ObservationClosedProperty, "True when this completion closed the observation (its last Open action), else false.");
        }

        // CA-005: main operation, Sync, inside the transaction. Every refusal is traced "ZAVA-REJECT" here before it
        // leaves the plug-in.
        private void Handle(ILocalPluginContext ctx)
        {
            try
            {
                Complete(ctx);
            }
            catch (InvalidPluginExecutionException rejection)
            {
                Rejections.Trace(ctx, rejection);
                throw;
            }
        }

        // Everything is validated before the one write; the read and the write run as the caller (ctx.Service).
        private static void Complete(ILocalPluginContext ctx)
        {
            Guid id = Rejections.ParseGuid(ctx.GetInputParameter<string>(CorrectiveActionIdParameter), CorrectiveActionIdParameter);

            string note = ctx.GetInputParameter<string>(CompletionNoteParameter)?.Trim();
            if (string.IsNullOrEmpty(note))
            {
                throw Rejections.Refuse(ProjectMessages.CompletionNoteRequired);
            }

            if (note.Length > MaxNoteLength)
            {
                throw Rejections.Refuse(ProjectMessages.CompletionNoteTooLong, MaxNoteLength, note.Length);
            }

            // Decided before any read of corrective actions: a failed read would end the transaction (CA-005/C10).
            if (!ctx.GetRequiredService<ICorrectiveActionAccessService>().CanReadCorrectiveActions(ctx.UserId))
            {
                throw Rejections.Refuse(ProjectMessages.NoAccessToCorrectiveActions);
            }

            // A row out of the caller's reach is not returned: refused as not found, like a missing one.
            zava_correctiveaction action = Query.For<zava_correctiveaction>()
                .Select(a => a.zava_status, a => a.OwnerId, a => a.zava_observation)
                .Where(a => a.zava_correctiveactionId, ConditionOperator.Equal, id)
                .FirstOrDefault(ctx.Service)
                ?? throw Rejections.Refuse(ProjectMessages.CorrectiveActionNotFound, id);

            // Who may complete it, before its status, so a caller who may not learns nothing of its state.
            if (!MayComplete(ctx, action))
            {
                throw Rejections.Refuse(ProjectMessages.CompleteNotAllowed);
            }

            // Only an Open action: a repeated call (e.g. a Copilot retry) is refused, not replayed.
            if (action.zava_status == null)
            {
                throw Rejections.Refuse(ProjectMessages.CorrectiveActionHasNoStatus);
            }

            if (action.zava_status != zava_correctiveaction.zava_statusOptionSet.Open)
            {
                throw Rejections.Refuse(ProjectMessages.CorrectiveActionNotOpen, action.zava_status.Value);
            }

            // OBS-005: the observation's status before the completion, read in the SYSTEM context (ctx.SystemService): the
            // caller may not read the observation. Only ObservationClosed comes out of it.
            Guid? observationId = action.zava_observation?.Id;
            zava_observation.zava_statusOptionSet? before = observationId.HasValue
                ? ObservationClosure.GetStatus(ctx.SystemService, observationId.Value)
                : null;

            // Sends none of the CA-001/CA-002 filtered columns, so they do not run on it; CA-006 does, finds the note and
            // keeps this completion date (the one returned). OBS-005's step closes a Triaged observation whose last Open
            // action this was, in this transaction.
            DateTime completedOn = DateTime.UtcNow;
            ctx.Service.Update(new zava_correctiveaction
            {
                Id = id,
                zava_status = zava_correctiveaction.zava_statusOptionSet.Done,
                zava_completionnote = note,
                zava_completedon = completedOn,
            });

            ctx.SetOutputParameter(StatusProperty, nameof(zava_correctiveaction.zava_statusOptionSet.Done));
            ctx.SetOutputParameter(CompletedOnProperty, completedOn);

            // True only when this call made OBS-005 close it: Triaged before the update, Closed after.
            bool observationClosed = before == zava_observation.zava_statusOptionSet.Triaged
                && ObservationClosure.GetStatus(ctx.SystemService, observationId.Value) == zava_observation.zava_statusOptionSet.Closed;
            ctx.SetOutputParameter(ObservationClosedProperty, observationClosed);
        }

        // CA-005: the owner (a user), or a site supervisor of the action's observation's site (a member of its owner team
        // "<site name> team"). The observation is read only for a caller who supervises some site, and as the caller.
        private static bool MayComplete(ILocalPluginContext ctx, zava_correctiveaction action)
        {
            if (action.OwnerId != null && action.OwnerId.LogicalName == SystemUserLogicalName && action.OwnerId.Id == ctx.UserId)
            {
                return true;
            }

            IReadOnlyCollection<Guid> sites = ctx.GetRequiredService<IMyCorrectiveActionsService>().GetSupervisedSiteIds(ctx.UserId);
            if (sites.Count == 0 || action.zava_observation == null)
            {
                return false;
            }

            EntityReference site = Query.For<zava_observation>()
                .Select(o => o.zava_site)
                .Where(o => o.zava_observationId, ConditionOperator.Equal, action.zava_observation.Id)
                .FirstOrDefault(ctx.Service)?.zava_site;
            return site != null && sites.Contains(site.Id);
        }
    }
}
