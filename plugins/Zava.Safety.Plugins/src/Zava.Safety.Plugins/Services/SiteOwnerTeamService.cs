namespace Zava.Safety.Plugins.Services
{
    using System.Collections.Generic;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Querying;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The owner team of a site (SITE-002): the one owner team named exactly "&lt;site name&gt; team", the
    /// convention scripts/load_sample_data.py also follows.
    /// </summary>
    public interface ISiteOwnerTeamService
    {
        /// <summary>Finds the owner team of a site (SITE-002).</summary>
        /// <param name="site">The zava_site reference; only its id is used (the name it may carry is ignored).</param>
        /// <returns>The team reference.</returns>
        /// <exception cref="InvalidPluginExecutionException">No such site, or not exactly one owner team with the expected name.</exception>
        EntityReference GetOwnerTeam(EntityReference site);

        /// <summary>Finds the owner team of a site (SITE-002), refusing with the caller's own messages.</summary>
        /// <param name="site">The zava_site reference; only its id is used.</param>
        /// <param name="missingMessage">The refusal when no owner team has the expected name ({0} = that name).</param>
        /// <param name="ambiguousMessage">The refusal when several have it ({0} = that name).</param>
        /// <returns>The team reference.</returns>
        /// <exception cref="InvalidPluginExecutionException">No such site, or not exactly one owner team with the expected name.</exception>
        EntityReference GetOwnerTeam(EntityReference site, string missingMessage, string ambiguousMessage);
    }

    /// <summary>
    /// Implements <see cref="ISiteOwnerTeamService"/> (SITE-002). Reads with the service it is given: SYSTEM,
    /// registered in ProjectServices (the reporter may not read teams).
    /// </summary>
    public sealed class SiteOwnerTeamService(IOrganizationService service) : ISiteOwnerTeamService
    {
        /// <summary>The suffix of a site owner team's name: "&lt;site name&gt; team" (SITE-002).</summary>
        public const string TeamNameSuffix = " team";

        /// <summary>
        /// The site name an owner team is named after ("&lt;site name&gt; team", SITE-002), or null when the name does not
        /// follow the convention. Case-insensitive, as Dataverse compares the names when it finds the team.
        /// </summary>
        /// <param name="teamName">The team name.</param>
        /// <returns>The site name, or null.</returns>
        public static string SiteNameOf(string teamName) =>
            teamName != null && teamName.Length > TeamNameSuffix.Length && teamName.EndsWith(TeamNameSuffix, System.StringComparison.OrdinalIgnoreCase)
                ? teamName.Substring(0, teamName.Length - TeamNameSuffix.Length)
                : null;

        private readonly IOrganizationService _service = service;

        /// <inheritdoc />
        public EntityReference GetOwnerTeam(EntityReference site) =>
            GetOwnerTeam(site, ProjectMessages.SiteOwnerTeamMissing, ProjectMessages.SiteOwnerTeamAmbiguous);

        /// <inheritdoc />
        public EntityReference GetOwnerTeam(EntityReference site, string missingMessage, string ambiguousMessage)
        {
            // The stored name decides: the Name of a lookup in a request is set by the client.
            zava_site row = Query.For<zava_site>()
                .Select(x => x.zava_name)
                .Where(x => x.zava_siteId, ConditionOperator.Equal, site.Id)
                .FirstOrDefault(_service)
                ?? throw Rejections.Refuse(ProjectMessages.SiteNotFound, site.Id);

            string teamName = row.zava_name + TeamNameSuffix;

            // Two rows are enough to tell "exactly one" from "several".
            List<Team> teams = Query.For<Team>()
                .Select(t => t.Name)
                .Where(t => t.Name, ConditionOperator.Equal, teamName)
                .Where(t => t.TeamType, ConditionOperator.Equal, (int)Team.TeamTypeOptionSet.Owner)
                .Top(2)
                .ToList(_service);

            if (teams.Count == 0)
            {
                throw Rejections.Refuse(missingMessage, teamName);
            }

            if (teams.Count > 1)
            {
                throw Rejections.Refuse(ambiguousMessage, teamName);
            }

            return teams[0].ToEntityReference();
        }
    }
}
