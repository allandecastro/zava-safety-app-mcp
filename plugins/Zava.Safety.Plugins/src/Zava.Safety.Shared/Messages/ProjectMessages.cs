namespace Zava.Safety.Shared.Messages
{
    /// <summary>
    /// The user-facing message texts of the Zava Safety plug-ins, in one place (English only, by decision of the
    /// rules zava-triage-risk-rules). Each text is a <see cref="string.Format(string, object[])"/> template.
    /// </summary>
    public static class ProjectMessages
    {
        /// <summary>RMX-001: severity outside 1 to 5. {0} = the value received.</summary>
        public const string SeverityOutOfRange = "Severity must be between 1 and 5 (received {0}).";

        /// <summary>RMX-001: likelihood outside 1 to 5. {0} = the value received.</summary>
        public const string LikelihoodOutOfRange = "Likelihood must be between 1 and 5 (received {0}).";

        /// <summary>RMX-001: no risk matrix row. {0} = severity, {1} = likelihood.</summary>
        public const string RiskMatrixRowMissing = "No risk matrix row exists for severity {0} and likelihood {1}. Ask an administrator to complete the risk matrix.";

        /// <summary>SITE-001 / OBS-001: no observation with this id. {0} = the id.</summary>
        public const string ObservationNotFound = "Observation {0} does not exist.";

        /// <summary>SITE-001: the observation has no site. {0} = the observation id.</summary>
        public const string ObservationHasNoSite = "Observation {0} has no site.";

        /// <summary>SITE-001: the site has no HSE lead. {0} = the site name.</summary>
        public const string SiteHasNoHseLead = "Site '{0}' has no HSE lead. Set the HSE lead of the site before confirming the triage.";

        /// <summary>OBS-001, CA-005: a parameter that must be a GUID is not. {0} = the parameter name, {1} = the value.</summary>
        public const string NotAGuid = "{0} '{1}' is not a valid GUID.";

        /// <summary>OBS-001: DuplicateOfId points to the observation itself.</summary>
        public const string DuplicateOfItself = "An observation cannot be a duplicate of itself.";

        /// <summary>OBS-001: DuplicateOfId points to no observation. {0} = the id.</summary>
        public const string DuplicateOfNotFound = "The observation {0} given as DuplicateOfId does not exist.";

        /// <summary>OBS-001: the AreaId given to zava_ConfirmTriage does not exist (or the caller cannot read it).</summary>
        public const string AreaNotFound = "The area {0} does not exist.";

        /// <summary>OBS-001: the AreaId given to zava_ConfirmTriage is an inactive area.</summary>
        public const string AreaInactive = "The area {0} is inactive.";

        /// <summary>OBS-001: the AreaId given to zava_ConfirmTriage is an area of another site.</summary>
        public const string AreaOfAnotherSite = "The area {0} does not belong to the site of the observation.";

        /// <summary>OBS-001/C14: a triage of an observation without area, and no AreaId given.</summary>
        public const string ObservationHasNoArea = "The observation has no area. Choose the area of the observation (AreaId) before confirming the triage.";

        /// <summary>OBS-001: the observation is not New. {0} = its current status label.</summary>
        public const string ObservationAlreadyProcessed = "Observation is already {0}. Only a New observation can be confirmed.";

        /// <summary>OBS-001: the observation has no status, so it is not New.</summary>
        public const string ObservationHasNoStatus = "Observation has no status. Only a New observation can be confirmed.";

        /// <summary>CA-002: due date beyond the matrix window. {0} = due date, {1} = latest allowed date, {2} = risk level, {3} = due days.</summary>
        public const string DueDateTooLate = "The due date {0:yyyy-MM-dd} is too late: for a {2} risk the corrective action must be due within {3} days, by {1:yyyy-MM-dd} at the latest.";

        /// <summary>OBS-002: an anonymous observation without site.</summary>
        public const string AnonymousObservationHasNoSite = "An anonymous observation needs a site: it is assigned to the owner team of its site, so it cannot be saved without one.";

        /// <summary>SITE-002: no site with this id. {0} = the id.</summary>
        public const string SiteNotFound = "Site {0} does not exist.";

        /// <summary>SITE-002: no owner team with the expected name. {0} = the expected team name.</summary>
        public const string SiteOwnerTeamMissing = "No owner team named '{0}' exists. An anonymous observation is assigned to the owner team of its site: ask an administrator to create the owner team '{0}'.";

        /// <summary>SITE-002: several owner teams with the expected name. {0} = the team name (no count: it is read as SYSTEM).</summary>
        public const string SiteOwnerTeamAmbiguous = "Several owner teams are named '{0}'. An anonymous observation must go to exactly one owner team: ask an administrator to keep only one.";

        /// <summary>CA-005: no corrective action with this id, or the caller cannot read it. {0} = the id.</summary>
        public const string CorrectiveActionNotFound = "Corrective action {0} does not exist or you cannot read it.";

        /// <summary>CA-005: the corrective action is not Open. {0} = its current status label.</summary>
        public const string CorrectiveActionNotOpen = "The corrective action is {0}. Only an Open corrective action can be completed.";

        /// <summary>CA-005: the corrective action has no status, so it is not Open.</summary>
        public const string CorrectiveActionHasNoStatus = "The corrective action has no status. Only an Open corrective action can be completed.";

        /// <summary>CA-005: the completion note is empty or whitespace.</summary>
        public const string CompletionNoteRequired = "A completion note is required.";

        /// <summary>CA-005: the completion note is too long once trimmed. {0} = the maximum, {1} = its length.</summary>
        public const string CompletionNoteTooLong = "The completion note can be at most {0} characters (received {1}).";

        /// <summary>
        /// CA-003, CA-004, CA-005: the caller holds no Read privilege on corrective actions (e.g. Zava Field Worker). The
        /// Message output of the two read APIs, and the refusal of zava_CompleteCorrectiveAction.
        /// </summary>
        public const string NoAccessToCorrectiveActions = "You do not have access to corrective actions.";

        /// <summary>CA-005: the caller is neither the owner of the action nor a site supervisor of its site.</summary>
        public const string CompleteNotAllowed = "Only the owner of this corrective action or a site supervisor of its site can complete it.";

        /// <summary>OBS-001: no owner team for the site of a triaged observation. {0} = the expected team name.</summary>
        public const string TriageSiteOwnerTeamMissing = "No owner team named '{0}' exists. The corrective action of a triage is shared with the owner team of the observation's site: ask an administrator to create the owner team '{0}' before confirming the triage.";

        /// <summary>OBS-001: several owner teams for the site of a triaged observation. {0} = the team name.</summary>
        public const string TriageSiteOwnerTeamAmbiguous = "Several owner teams are named '{0}'. The corrective action of a triage is shared with exactly one owner team: ask an administrator to keep only one.";

        /// <summary>OBS-001: a triage of an observation without equipment, and no Equipment input.</summary>
        public const string ObservationHasNoEquipment = "The observation has no equipment. Choose the equipment of the observation (Equipment) before confirming the triage.";

        /// <summary>OBS-001: the Equipment input is not a choice label of zava_equipment. {0} = the input, {1} = the labels.</summary>
        public const string EquipmentUnknown = "The equipment '{0}' is not known. Use one of: {1}.";

        /// <summary>OBS-001: a triage of an observation without type, event date and time or description. {0} = the missing fields.</summary>
        public const string ObservationIncompleteForTriage = "The observation cannot be triaged yet. Missing: {0}. Complete the observation before confirming the triage.";

        /// <summary>OBS-004: an observation saved as Triaged without the fields a triage needs. {0} = the missing fields.</summary>
        public const string TriagedNeedsFields = "An observation can be set to Triaged only with a severity, a likelihood, an area, an equipment, a type, an event date and time and a description. Missing: {0}. Use Confirm triage.";

        /// <summary>CA-006: a corrective action saved as Done without a completion note (empty or blank).</summary>
        public const string DoneNeedsCompletionNote = "A corrective action can be set to Done only with a completion note. Write what was done in the completion note.";

        /// <summary>CA-007: a corrective action created without a due date, or updated to clear it.</summary>
        public const string CorrectiveActionNeedsDueDate = "A corrective action needs a due date. Set the due date before saving.";

        /// <summary>OBS-005: an observation set to Closed while it has Open corrective actions. {0} = how many (counted as SYSTEM).</summary>
        public const string ObservationHasOpenActions = "The observation cannot be closed: it still has {0} open corrective action(s). Complete them first.";

        /// <summary>OBS-005: a corrective action created on a Closed observation.</summary>
        public const string CorrectiveActionOnClosedObservation = "A corrective action cannot be added to a Closed observation.";

        /// <summary>OBS-005: a corrective action set back to Open while its observation is Closed.</summary>
        public const string CorrectiveActionReopenOnClosedObservation = "This corrective action cannot be reopened: its observation is Closed.";

        /// <summary>OBS-005: an Open corrective action moved onto a Closed observation.</summary>
        public const string CorrectiveActionMoveOntoClosedObservation = "An Open corrective action cannot be moved to a Closed observation.";

        /// <summary>OBS-006: zava_ConfirmTriage called on an observation of type Good practice (either branch).</summary>
        public const string GoodPracticeNotTriaged = "A good practice is not triaged: close it once acknowledged.";
    }
}
