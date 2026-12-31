namespace HeroPlanner.Core.Models
{
    public enum HistoryActionKind
    {
        Perk = 0,
        Attribute = 1,
        Focus = 2,
        ResetBranch = 3
    }

    public enum HistoryReasonCode
    {
        Ordered = 0,
        SmartLowestFactor = 1,
        SmartHighestGain = 2,
        PlannedPerk = 3,
        ConfirmedReset = 4
    }

    public sealed class PlanHistoryEntry
    {
        public double TimestampHours { get; set; }

        public HistoryActionKind ActionKind { get; set; }

        public string TargetId { get; set; } = string.Empty;

        public int BeforeValue { get; set; }

        public int AfterValue { get; set; }

        public HistoryReasonCode ReasonCode { get; set; }

        /// <summary>
        /// Numeric metric or gold cost associated with the action:
        /// learning factor for SmartLowestFactor, total learning gain for SmartHighestGain,
        /// gold price for ConfirmedReset, 0 for Ordered/PlannedPerk.
        /// </summary>
        public double MetricOrPrice { get; set; }

        public PlanHistoryEntry Clone()
        {
            return new PlanHistoryEntry
            {
                TimestampHours = TimestampHours,
                ActionKind = ActionKind,
                TargetId = TargetId,
                BeforeValue = BeforeValue,
                AfterValue = AfterValue,
                ReasonCode = ReasonCode,
                MetricOrPrice = MetricOrPrice
            };
        }
    }
}
