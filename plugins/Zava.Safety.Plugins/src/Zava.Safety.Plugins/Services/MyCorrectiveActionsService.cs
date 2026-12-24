namespace Zava.Safety.Plugins.Services
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Vela.Querying;
    using Zava.Safety.Shared.Messages;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The caller's corrective actions, shared by zava_GetMyCorrectiveActions (CA-003), zava_GetMyCorrectiveActionDetails
    /// (CA-004) and zava_CompleteCorrectiveAction (CA-005), so the three agree on who sees and completes what.
    /// Registered in ProjectServices on the caller's service: a user only gets the actions their security role (and the
    /// records shared with their teams) lets them read.
    /// </summary>
    public interface IMyCorrectiveActionsService
    {
        /// <summary>
        /// CA-003, CA-004: the caller's Open corrective actions, their counts and the Message. Without the Read privilege
        /// on corrective actions: no action, zero counts and the no-access Message, with no read of corrective actions.
        /// Otherwise, for a site supervisor (<see cref="GetSupervisedSiteIds"/> not empty) the Open actions whose
        /// observation's site is one of theirs, for anyone else the Open actions they own; in the CA-004 order: due
        /// date ascending, those without due date last, ties by title (ordinal) then id.
        /// </summary>
        /// <param name="callerId">The calling user (ctx.UserId).</param>
        /// <param name="todayUtc">Today as a UTC date.</param>
        /// <returns>All the actions in scope (not a page), their summary and the Message ("" normally).</returns>
        MyCorrectiveActionsResult Load(Guid callerId, DateTime todayUtc);

        /// <summary>
        /// The sites the caller supervises: those whose owner team, named "&lt;site name&gt; team" (SITE-002), has the caller
        /// as a member. Read as the caller.
        /// </summary>
        /// <param name="callerId">The calling user.</param>
        /// <returns>The zava_site ids, empty for a caller who supervises no site.</returns>
        IReadOnlyCollection<Guid> GetSupervisedSiteIds(Guid callerId);

        /// <summary>
        /// The CA-003 counts of a set of Open actions: how many, how many overdue on <paramref name="todayUtc"/>, and the
        /// earliest due date that is not overdue (today or later). The one computation behind both zava_GetMyCorrectiveActions and
        /// zava_GetMyCorrectiveActionDetails, so the two cannot drift.
        /// </summary>
        /// <param name="openActions">All the caller's Open actions (not a page of them).</param>
        /// <param name="todayUtc">Today as a UTC date.</param>
        /// <returns>The counts and the next due date.</returns>
        MyCorrectiveActionsSummary Summarize(IReadOnlyList<MyCorrectiveAction> openActions, DateTime todayUtc);
    }

    /// <summary>What <see cref="IMyCorrectiveActionsService.Load"/> returns.</summary>
    public sealed class MyCorrectiveActionsResult
    {
        /// <summary>Gets or sets the Open actions in scope, in the CA-004 order.</summary>
        public IReadOnlyList<MyCorrectiveAction> Actions { get; set; }

        /// <summary>Gets or sets their CA-003 summary.</summary>
        public MyCorrectiveActionsSummary Summary { get; set; }

        /// <summary>Gets or sets the Message output: "", or the reason the caller gets nothing (no access).</summary>
        public string Message { get; set; }
    }

    /// <summary>The CA-003 summary of the caller's Open corrective actions.</summary>
    public sealed class MyCorrectiveActionsSummary
    {
        /// <summary>Gets or sets the number of Open actions.</summary>
        public int OpenCount { get; set; }

        /// <summary>Gets or sets the number of those whose due date is before today (UTC date).</summary>
        public int OverdueCount { get; set; }

        /// <summary>
        /// Gets or sets the earliest due date among them that is not overdue (today or later, UTC date) as
        /// <see cref="MyCorrectiveAction.DateFormat"/>, or "" when none is due today or later. Overdue actions are only
        /// counted in <see cref="OverdueCount"/>.
        /// </summary>
        public string NextDueDate { get; set; }
    }

    /// <summary>An Open corrective action of the caller, as CA-003 and CA-004 return it.</summary>
    public sealed class MyCorrectiveAction
    {
        /// <summary>The format of every date the Custom APIs return (CA-003, CA-004): "yyyy-MM-dd".</summary>
        public const string DateFormat = "yyyy-MM-dd";

        /// <summary>Gets or sets the zava_correctiveaction id.</summary>
        public Guid Id { get; set; }

        /// <summary>Gets or sets the name of the action (zava_name).</summary>
        public string Title { get; set; }

        /// <summary>Gets or sets the description of the action (zava_description).</summary>
        public string Description { get; set; }

        /// <summary>Gets or sets the id of its observation, or null.</summary>
        public Guid? ObservationId { get; set; }

        /// <summary>Gets or sets the name of its observation, or null when it has none or the caller cannot read it.</summary>
        public string ObservationTitle { get; set; }

        /// <summary>Gets or sets the name of the observation's site, or null when there is none or the caller cannot read it.</summary>
        public string SiteName { get; set; }

        /// <summary>Gets or sets the due date (a date, no time), or null.</summary>
        public DateTime? DueDate { get; set; }

        /// <summary>Gets or sets the risk level, or null.</summary>
        public Zava_risklevel? RiskLevel { get; set; }

        /// <summary>Whether the action is overdue on <paramref name="todayUtc"/>: its due date is before that date.</summary>
        /// <param name="todayUtc">Today as a UTC date.</param>
        /// <returns>True when overdue; false without due date.</returns>
        public bool IsOverdueOn(DateTime todayUtc) => DueDate.HasValue && DueDate.Value.Date < todayUtc.Date;
    }

    /// <inheritdoc />
    public sealed class MyCorrectiveActionsService(IOrganizationService service, ICorrectiveActionAccessService access) : IMyCorrectiveActionsService
    {
        private const string ObservationAlias = "observation";

        private const string SiteAlias = "site";

        private const string MembershipAlias = "membership";

        private readonly IOrganizationService _service = service;

        private readonly ICorrectiveActionAccessService _access = access;

        /// <inheritdoc />
        public MyCorrectiveActionsResult Load(Guid callerId, DateTime todayUtc)
        {
            // Decided before any read: a failed read would end the transaction, it cannot be caught and continued.
            if (!_access.CanReadCorrectiveActions(callerId))
            {
                var none = new List<MyCorrectiveAction>();
                return new MyCorrectiveActionsResult
                {
                    Actions = none,
                    Summary = Summarize(none, todayUtc),
                    Message = ProjectMessages.NoAccessToCorrectiveActions,
                };
            }

            IReadOnlyList<MyCorrectiveAction> actions = GetOpenActions(callerId, GetSupervisedSiteIds(callerId));
            return new MyCorrectiveActionsResult
            {
                Actions = actions,
                Summary = Summarize(actions, todayUtc),
                Message = string.Empty,
            };
        }

        /// <inheritdoc />
        public IReadOnlyCollection<Guid> GetSupervisedSiteIds(Guid callerId)
        {
            // The caller's owner teams, then the sites they are named after (SITE-002).
            List<string> siteNames = Query.For<Team>()
                .Select(t => t.Name)
                .Where(t => t.TeamType, ConditionOperator.Equal, (int)Team.TeamTypeOptionSet.Owner)
                .Link<TeamMembership>(t => t.TeamId, m => m.TeamId, JoinOperator.Inner, MembershipAlias, m => m
                    .Where(x => x.SystemUserId, ConditionOperator.Equal, callerId))
                .ToList(_service)
                .Select(t => SiteOwnerTeamService.SiteNameOf(t.Name))
                .Where(n => n != null)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (siteNames.Count == 0)
            {
                return new Guid[0];
            }

            return Query.For<zava_site>()
                .Select(x => x.zava_name)
                .WhereIn(x => x.zava_name, siteNames)
                .ToList(_service)
                .Select(x => x.Id)
                .ToList();
        }

        // A site supervisor: the Open actions of their sites (inner link: the observation must be readable and of one of
        // those sites). Anyone else: the Open actions they own, the observation and site links outer, so an action whose
        // observation or site is missing or out of read scope is still listed.
        private IReadOnlyList<MyCorrectiveAction> GetOpenActions(Guid callerId, IReadOnlyCollection<Guid> supervisedSiteIds)
        {
            bool supervisor = supervisedSiteIds.Count > 0;
            var query = Query.For<zava_correctiveaction>()
                .Select(a => a.zava_name, a => a.zava_description, a => a.zava_observation, a => a.zava_duedate, a => a.zava_risklevel)
                .Where(a => a.zava_status, ConditionOperator.Equal, (int)zava_correctiveaction.zava_statusOptionSet.Open)
                .Link<zava_observation>(a => a.zava_observation, o => o.zava_observationId, supervisor ? JoinOperator.Inner : JoinOperator.LeftOuter, ObservationAlias, o =>
                {
                    o.Select(x => x.zava_name)
                        .Link<zava_site>(x => x.zava_site, x => x.zava_siteId, JoinOperator.LeftOuter, SiteAlias, l => l.Select(x => x.zava_name));
                    if (supervisor)
                    {
                        o.WhereIn(x => x.zava_site, supervisedSiteIds);
                    }
                });
            if (!supervisor)
            {
                query = query.Where(a => a.OwnerId, ConditionOperator.Equal, callerId);
            }

            List<zava_correctiveaction> rows = query.ToList(_service);

            return rows
                .Select(Map)
                .OrderBy(a => a.DueDate.HasValue ? 0 : 1)
                .ThenBy(a => a.DueDate)
                .ThenBy(a => a.Title ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(a => a.Id)
                .ToList();
        }

        /// <inheritdoc />
        public MyCorrectiveActionsSummary Summarize(IReadOnlyList<MyCorrectiveAction> openActions, DateTime todayUtc)
        {
            // Not overdue = the complement of IsOverdueOn, so an action due today is the next due date.
            DateTime? next = openActions.Where(a => a.DueDate.HasValue && !a.IsOverdueOn(todayUtc)).Select(a => a.DueDate).Min();
            return new MyCorrectiveActionsSummary
            {
                OpenCount = openActions.Count,
                OverdueCount = openActions.Count(a => a.IsOverdueOn(todayUtc)),
                NextDueDate = next.HasValue ? next.Value.ToString(MyCorrectiveAction.DateFormat, CultureInfo.InvariantCulture) : string.Empty,
            };
        }

        private static MyCorrectiveAction Map(zava_correctiveaction row) => new MyCorrectiveAction
        {
            Id = row.Id,
            Title = row.zava_name,
            Description = row.zava_description,
            ObservationId = row.zava_observation?.Id,
            ObservationTitle = Aliased(row, ObservationAlias + ".zava_name"),
            SiteName = Aliased(row, SiteAlias + ".zava_name"),
            DueDate = row.zava_duedate?.Date,
            RiskLevel = row.zava_risklevel,
        };

        private static string Aliased(Entity row, string key) =>
            row.Contains(key) ? row.GetAttributeValue<AliasedValue>(key)?.Value as string : null;
    }
}
