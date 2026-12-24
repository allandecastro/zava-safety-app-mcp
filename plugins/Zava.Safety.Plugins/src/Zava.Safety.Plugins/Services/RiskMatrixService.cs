namespace Zava.Safety.Plugins.Services
{
    using System;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Querying;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The risk matrix rules shared by every Zava Safety plug-in: RMX-001 (risk level and due days of a severity and
    /// likelihood pair) and SITE-001 (the HSE lead of an observation's site).
    /// </summary>
    public interface IRiskMatrixService
    {
        /// <summary>Reads the zava_riskmatrix row of the pair (RMX-001).</summary>
        /// <param name="severity">Severity, 1 to 5.</param>
        /// <param name="likelihood">Likelihood, 1 to 5.</param>
        /// <returns>The risk level and the due days of the pair.</returns>
        /// <exception cref="InvalidPluginExecutionException">A value outside 1 to 5, or no row for the pair.</exception>
        RiskResult GetRisk(int severity, int likelihood);

        /// <summary>Reads the HSE lead of the site of an observation (SITE-001).</summary>
        /// <param name="observationId">The zava_observation id.</param>
        /// <returns>The site's zava_hselead (a systemuser reference).</returns>
        /// <exception cref="InvalidPluginExecutionException">No such observation, no site on it, or no HSE lead on the site.</exception>
        EntityReference GetSiteHseLead(Guid observationId);
    }

    /// <summary>
    /// Reads the risk of a severity and likelihood pair (RMX-001) as SYSTEM: registered in ProjectServices on
    /// context.SystemService, for OBS-003 only (HSE lead decision: a reporter without Read on zava_riskmatrix still gets
    /// the matrix level). Only the level and due days of the pair come out of it.
    /// </summary>
    public interface ISystemRiskMatrixReader
    {
        /// <summary>Reads the zava_riskmatrix row of the pair (RMX-001), as SYSTEM.</summary>
        /// <param name="severity">Severity, 1 to 5.</param>
        /// <param name="likelihood">Likelihood, 1 to 5.</param>
        /// <returns>The risk level and the due days of the pair.</returns>
        /// <exception cref="InvalidPluginExecutionException">A value outside 1 to 5, or no row for the pair.</exception>
        RiskResult GetRisk(int severity, int likelihood);
    }

    /// <summary>The risk of a severity and likelihood pair, as the risk matrix defines it (RMX-001).</summary>
    public sealed class RiskResult(Zava_risklevel level, int dueDays)
    {
        /// <summary>The risk level of the pair.</summary>
        public Zava_risklevel Level { get; } = level;

        /// <summary>The number of days a corrective action of this risk may take.</summary>
        public int DueDays { get; } = dueDays;
    }

    /// <summary>
    /// Implements <see cref="ISystemRiskMatrixReader"/> (RMX-001) over <see cref="RiskMatrixService"/>. Registered in
    /// ProjectServices on SYSTEM; the object holds no other operation, so GetSiteHseLead is never reachable as SYSTEM.
    /// </summary>
    public sealed class SystemRiskMatrixReader(IOrganizationService systemService) : ISystemRiskMatrixReader
    {
        private readonly RiskMatrixService _matrix = new RiskMatrixService(systemService);

        /// <inheritdoc />
        public RiskResult GetRisk(int severity, int likelihood) => _matrix.GetRisk(severity, likelihood);
    }

    /// <summary>
    /// Implements <see cref="IRiskMatrixService"/> (RMX-001, SITE-001). Reads with the service it is given: the
    /// calling user's (ctx.Service), registered in ProjectServices (and SYSTEM inside SystemRiskMatrixReader).
    /// </summary>
    public sealed class RiskMatrixService(IOrganizationService service) : IRiskMatrixService
    {
        private readonly IOrganizationService _service = service;

        private const int MinScale = 1;
        private const int MaxScale = 5;

        /// <inheritdoc />
        public RiskResult GetRisk(int severity, int likelihood)
        {
            if (severity < MinScale || severity > MaxScale)
            {
                throw Rejections.Refuse(ProjectMessages.SeverityOutOfRange, severity);
            }

            if (likelihood < MinScale || likelihood > MaxScale)
            {
                throw Rejections.Refuse(ProjectMessages.LikelihoodOutOfRange, likelihood);
            }

            zava_riskmatrix row = Query.For<zava_riskmatrix>()
                .Select(m => m.zava_risklevel, m => m.zava_duedays)
                .Where(m => m.zava_severity, ConditionOperator.Equal, severity)
                .Where(m => m.zava_likelihood, ConditionOperator.Equal, likelihood)
                .FirstOrDefault(_service);

            // A row without risk level or due days cannot drive a decision: treated as missing.
            if (row?.zava_risklevel == null || row.zava_duedays == null)
            {
                throw Rejections.Refuse(ProjectMessages.RiskMatrixRowMissing, severity, likelihood);
            }

            return new RiskResult(row.zava_risklevel.Value, row.zava_duedays.Value);
        }

        /// <inheritdoc />
        public EntityReference GetSiteHseLead(Guid observationId)
        {
            zava_observation observation = Query.For<zava_observation>()
                .Select(o => o.zava_site)
                .Where(o => o.zava_observationId, ConditionOperator.Equal, observationId)
                .FirstOrDefault(_service)
                ?? throw Rejections.Refuse(ProjectMessages.ObservationNotFound, observationId);

            if (observation.zava_site == null)
            {
                throw Rejections.Refuse(ProjectMessages.ObservationHasNoSite, observationId);
            }

            zava_site site = Query.For<zava_site>()
                .Select(x => x.zava_name, x => x.zava_hselead)
                .Where(x => x.zava_siteId, ConditionOperator.Equal, observation.zava_site.Id)
                .FirstOrDefault(_service);

            // A site row that no longer exists gives no HSE lead either.
            return site?.zava_hselead
                ?? throw Rejections.Refuse(ProjectMessages.SiteHasNoHseLead, site?.zava_name ?? observation.zava_site.Id.ToString());
        }
    }
}
