namespace Zava.Safety.Plugins
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Observation = Zava.Safety.Shared.Models.Generated.zava_observation;

    /// <summary>
    /// The fields a triage needs on an observation (OBS-001, OBS-004), with their names in the refusal messages, and the
    /// English choice labels of zava_equipment that the Equipment input of zava_ConfirmTriage accepts.
    /// </summary>
    public static class ObservationFields
    {
        private static readonly IReadOnlyList<KeyValuePair<string, Observation.zava_equipmentOptionSet>> EquipmentLabels =
            new[]
            {
                Pair("Forklift", Observation.zava_equipmentOptionSet.Forklift),
                Pair("Conveyor", Observation.zava_equipmentOptionSet.Conveyor),
                Pair("Press", Observation.zava_equipmentOptionSet.Press),
                Pair("Crane", Observation.zava_equipmentOptionSet.Crane),
                Pair("Ladder", Observation.zava_equipmentOptionSet.Ladder),
                Pair("Chemical storage", Observation.zava_equipmentOptionSet.Chemicalstorage),
                Pair("Other", Observation.zava_equipmentOptionSet.Other),
            };

        /// <summary>The equipment labels, for a message: "Forklift, Conveyor, ..., Other".</summary>
        public static string EquipmentLabelList => Join(EquipmentLabels.Select(pair => pair.Key));

        /// <summary>
        /// The equipment of an English choice label of zava_equipment (LCID 1033: "Forklift", "Conveyor", "Press", "Crane",
        /// "Ladder", "Chemical storage", "Other"), matched trimmed and case-insensitive. Any other text, a choice value
        /// included, gives null.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <returns>The equipment, or null when the label is not known.</returns>
        public static Observation.zava_equipmentOptionSet? ParseEquipment(string label)
        {
            string trimmed = label?.Trim();
            foreach (KeyValuePair<string, Observation.zava_equipmentOptionSet> pair in EquipmentLabels)
            {
                if (string.Equals(pair.Key, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return pair.Value;
                }
            }

            return null;
        }

        /// <summary>
        /// The names of the fields a Triaged observation lacks (OBS-004), in a fixed order: "Severity", "Likelihood", "Area",
        /// "Equipment", "Type", "Event date and time", "Description". A blank description counts as missing.
        /// </summary>
        /// <param name="o">The observation as it will be saved (Target over the stored values).</param>
        /// <returns>The missing field names; empty when none is missing.</returns>
        public static IReadOnlyList<string> MissingForTriaged(Observation o)
        {
            var missing = new List<string>();
            Add(missing, o.zava_severity == null, "Severity");
            Add(missing, o.zava_likelihood == null, "Likelihood");
            Add(missing, o.zava_area == null, "Area");
            Add(missing, o.zava_equipment == null, "Equipment");
            missing.AddRange(MissingReportFields(o));
            return missing;
        }

        /// <summary>
        /// The names of the report fields an observation lacks for a triage (OBS-001/C21): "Type", "Event date and time",
        /// "Description" (blank counts as missing).
        /// </summary>
        /// <param name="o">The observation.</param>
        /// <returns>The missing field names; empty when none is missing.</returns>
        public static IReadOnlyList<string> MissingReportFields(Observation o)
        {
            var missing = new List<string>();
            Add(missing, o.zava_type == null, "Type");
            Add(missing, o.zava_eventdatetime == null, "Event date and time");
            Add(missing, string.IsNullOrWhiteSpace(o.zava_description), "Description");
            return missing;
        }

        /// <summary>
        /// The observation an update leaves (OBS-004): the stored values of <paramref name="preImage"/>, overlaid with every
        /// column the <paramref name="target"/> carries (a column sent empty is empty).
        /// </summary>
        /// <param name="target">The Target of the update.</param>
        /// <param name="preImage">The stored values.</param>
        /// <returns>A new observation holding the merged values.</returns>
        public static Observation Merge(Observation target, Observation preImage)
        {
            var merged = new Observation();
            if (preImage != null)
            {
                foreach (KeyValuePair<string, object> attribute in preImage.Attributes)
                {
                    merged[attribute.Key] = attribute.Value;
                }
            }

            foreach (KeyValuePair<string, object> attribute in target.Attributes)
            {
                merged[attribute.Key] = attribute.Value;
            }

            return merged;
        }

        /// <summary>Joins field names for a message: "Area, Equipment".</summary>
        /// <param name="names">The names.</param>
        /// <returns>The list.</returns>
        public static string Join(IEnumerable<string> names) => string.Join(", ", names.ToArray());

        private static void Add(List<string> missing, bool isMissing, string name)
        {
            if (isMissing)
            {
                missing.Add(name);
            }
        }

        private static KeyValuePair<string, Observation.zava_equipmentOptionSet> Pair(string label, Observation.zava_equipmentOptionSet value) =>
            new KeyValuePair<string, Observation.zava_equipmentOptionSet>(label, value);
    }
}
