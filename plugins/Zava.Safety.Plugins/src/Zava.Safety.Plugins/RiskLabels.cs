namespace Zava.Safety.Plugins
{
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The English labels of the risk levels that the Custom APIs return (OBS-001 RiskLevel, CA-004 riskLevel), fixed by
    /// the API contract, not by the user's language.
    /// </summary>
    public static class RiskLabels
    {
        /// <summary>The English label of a risk level: "Low", "Medium", "High" or "Critical".</summary>
        /// <param name="level">The risk level.</param>
        /// <returns>The label.</returns>
        public static string Of(Zava_risklevel level) => level switch
        {
            Zava_risklevel.Low => "Low",
            Zava_risklevel.Medium => "Medium",
            Zava_risklevel.High => "High",
            Zava_risklevel.Critical => "Critical",
            _ => level.ToString(),
        };
    }
}
