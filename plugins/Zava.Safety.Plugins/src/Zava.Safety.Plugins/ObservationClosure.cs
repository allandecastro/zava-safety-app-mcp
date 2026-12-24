namespace Zava.Safety.Plugins
{
    using System;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Querying;
    using CorrectiveAction = Zava.Safety.Shared.Models.Generated.zava_correctiveaction;
    using Observation = Zava.Safety.Shared.Models.Generated.zava_observation;

    /// <summary>
    /// The reads and the one write of OBS-005 (an observation is closed with its last open corrective action, and only
    /// then), shared by AnonymousObservationPlugin, CorrectiveActionRulesPlugin and zava_CompleteCorrectiveAction. Every
    /// caller passes <c>ctx.SystemService</c>, by design: the user completing or
    /// saving an action may not read every action of the observation, nor read or write the observation itself. Only a
    /// status and a count come out; the only write is the status Closed.
    /// </summary>
    public static class ObservationClosure
    {
        /// <summary>The status of an observation, read with <paramref name="system"/>; null when it has none or does not exist.</summary>
        /// <param name="system">The SYSTEM organization service.</param>
        /// <param name="observationId">The observation.</param>
        /// <returns>Its status.</returns>
        public static Observation.zava_statusOptionSet? GetStatus(IOrganizationService system, Guid observationId) =>
            Query.For<Observation>()
                .Select(o => o.zava_status)
                .Where(o => o.zava_observationId, ConditionOperator.Equal, observationId)
                .FirstOrDefault(system)?.zava_status;

        /// <summary>The number of Open corrective actions of an observation, counted with <paramref name="system"/>.</summary>
        /// <param name="system">The SYSTEM organization service.</param>
        /// <param name="observationId">The observation.</param>
        /// <returns>The count.</returns>
        public static int CountOpenActions(IOrganizationService system, Guid observationId) =>
            Query.For<CorrectiveAction>()
                .Select(a => a.zava_correctiveactionId)
                .Where(a => a.zava_observation, ConditionOperator.Equal, observationId)
                .Where(a => a.zava_status, ConditionOperator.Equal, (int)CorrectiveAction.zava_statusOptionSet.Open)
                .ToList(system)
                .Count;

        /// <summary>Sets an observation to Closed with <paramref name="system"/>, sending the status only.</summary>
        /// <param name="system">The SYSTEM organization service.</param>
        /// <param name="observationId">The observation.</param>
        public static void Close(IOrganizationService system, Guid observationId) =>
            system.Update(new Observation
            {
                Id = observationId,
                zava_status = Observation.zava_statusOptionSet.Closed,
            });
    }
}
