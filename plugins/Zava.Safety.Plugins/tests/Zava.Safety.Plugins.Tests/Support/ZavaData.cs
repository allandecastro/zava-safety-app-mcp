namespace Zava.Safety.Plugins.Tests.Support
{
    using System;
    using System.Collections.Generic;
    using Microsoft.Xrm.Sdk;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Test data shared by the Zava Safety tests: a risk matrix, sites, owner teams, observations. The matrix has
    /// a row for every pair except (2, 2), so RMX-001/C4 has a missing row to find.
    /// </summary>
    internal static class ZavaData
    {
        /// <summary>The pair with no matrix row.</summary>
        public const int MissingSeverity = 2;

        /// <summary>The pair with no matrix row.</summary>
        public const int MissingLikelihood = 2;

        /// <summary>The risk level and due days the seeded matrix gives a pair (the test oracle).</summary>
        public static (Zava_risklevel Level, int DueDays) Expected(int severity, int likelihood)
        {
            int score = severity * likelihood;
            if (score <= 4) return (Zava_risklevel.Low, 60);
            if (score <= 9) return (Zava_risklevel.Medium, 30);
            if (score <= 14) return (Zava_risklevel.High, 14);
            return (Zava_risklevel.Critical, 3);
        }

        /// <summary>The 24 seeded matrix rows (every pair of 1 to 5 except (2, 2)).</summary>
        public static Entity[] Matrix()
        {
            var rows = new List<Entity>();
            for (int s = 1; s <= 5; s++)
            {
                for (int l = 1; l <= 5; l++)
                {
                    if (s == MissingSeverity && l == MissingLikelihood)
                    {
                        continue;
                    }

                    (Zava_risklevel level, int days) = Expected(s, l);
                    rows.Add(new zava_riskmatrix
                    {
                        Id = Guid.NewGuid(),
                        zava_name = $"S{s} L{l}",
                        zava_severity = s,
                        zava_likelihood = l,
                        zava_risklevel = level,
                        zava_duedays = days,
                    });
                }
            }

            return rows.ToArray();
        }

        /// <summary>A site; <paramref name="hseLead"/> null leaves it without HSE lead.</summary>
        public static zava_site Site(Guid? hseLead) => new zava_site
        {
            Id = Guid.NewGuid(),
            zava_name = "Lyon plant",
            zava_country = "France",
            zava_hselead = hseLead.HasValue ? new EntityReference("systemuser", hseLead.Value) : null,
        };

        /// <summary>
        /// An observation at <paramref name="site"/> (null: no site), with a type, an event date and time and a description,
        /// as a reported observation has (a triage needs them, OBS-001/C21, OBS-004).
        /// </summary>
        public static zava_observation Observation(
            zava_site site,
            zava_observation.zava_statusOptionSet status = zava_observation.zava_statusOptionSet.New,
            int? severity = null,
            int? likelihood = null) => new zava_observation
        {
            Id = Guid.NewGuid(),
            zava_name = "Oil leak near press 3",
            zava_site = site?.ToEntityReference(),
            zava_status = status,
            zava_severity = severity,
            zava_likelihood = likelihood,
            zava_type = zava_observation.zava_typeOptionSet.Unsafecondition,
            zava_eventdatetime = new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc),
            zava_description = "Oil on the floor next to press 3.",
        };

        /// <summary>An area of <paramref name="site"/>.</summary>
        public static zava_area Area(zava_site site, string name = "Assembly line") => new zava_area
        {
            Id = Guid.NewGuid(),
            zava_name = name,
            zava_site = site.ToEntityReference(),
        };

        /// <summary>The name of the Lyon site in the org (SITE-002).</summary>
        public const string Lyon = "Zava Lyon";

        /// <summary>The name of the Rotterdam site in the org (SITE-002).</summary>
        public const string Rotterdam = "Zava Rotterdam";

        /// <summary>A site named <paramref name="name"/>, without HSE lead.</summary>
        public static zava_site NamedSite(string name) => new zava_site
        {
            Id = Guid.NewGuid(),
            zava_name = name,
        };

        /// <summary>An owner team named <paramref name="name"/> (SITE-002).</summary>
        public static Team OwnerTeam(string name) => new Team
        {
            Id = Guid.NewGuid(),
            Name = name,
            TeamType = Team.TeamTypeOptionSet.Owner,
        };

        /// <summary>Today as a UTC date, the start of the Create window.</summary>
        public static DateTime TodayUtc => DateTime.UtcNow.Date;

        /// <summary>
        /// A corrective action of <paramref name="observation"/> owned by the user <paramref name="ownerId"/> (CA-003 to
        /// CA-005). <paramref name="dueInDays"/> is relative to <see cref="TodayUtc"/>; null leaves it without due date.
        /// </summary>
        public static zava_correctiveaction CorrectiveAction(
            zava_observation observation,
            Guid ownerId,
            int? dueInDays,
            string name = "Fix the oil leak",
            zava_correctiveaction.zava_statusOptionSet? status = zava_correctiveaction.zava_statusOptionSet.Open,
            Zava_risklevel? riskLevel = null,
            string description = null) => new zava_correctiveaction
        {
            Id = Guid.NewGuid(),
            zava_name = name,
            zava_description = description,
            zava_observation = observation?.ToEntityReference(),
            zava_duedate = dueInDays.HasValue ? TodayUtc.AddDays(dueInDays.Value) : (DateTime?)null,
            zava_status = status,
            zava_risklevel = riskLevel,
            OwnerId = new EntityReference("systemuser", ownerId),
        };

        /// <summary>
        /// An environment variable definition (String) with its default value, and, when <paramref name="value"/> is
        /// not null, its active value record (CA-004).
        /// </summary>
        public static Entity[] EnvironmentVariable(string schemaName, string defaultValue, string value)
        {
            Guid definitionId = Guid.NewGuid();
            var rows = new List<Entity>
            {
                new Entity("environmentvariabledefinition", definitionId)
                {
                    ["schemaname"] = schemaName,
                    ["type"] = new OptionSetValue(100000000),
                    ["defaultvalue"] = defaultValue,
                },
            };
            if (value != null)
            {
                rows.Add(new Entity("environmentvariablevalue", Guid.NewGuid())
                {
                    ["environmentvariabledefinitionid"] = new EntityReference("environmentvariabledefinition", definitionId),
                    ["value"] = value,
                    ["statecode"] = new OptionSetValue(0),
                });
            }

            return rows.ToArray();
        }
    }
}
