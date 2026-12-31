using System.Collections.Generic;
using System.Runtime.Serialization;

namespace HeroPlanner.Core.Serialization
{
    public enum PlanOperation
    {
        Read = 0,
        Save = 1,
        Remove = 2,
        Quote = 3,
        Confirm = 4,
        Close = 5
    }

    public enum PlanStatus
    {
        Ok = 0,
        Stale = 1,
        Denied = 2,
        Invalid = 3,
        Quoted = 4,
        InsufficientGold = 5,
        Failed = 6
    }

    [DataContract]
    public sealed class DevelopmentPlanDto
    {
        [DataMember(Name = "focusMode", Order = 0)]
        public int FocusMode { get; set; }

        [DataMember(Name = "attributeMode", Order = 1)]
        public int AttributeMode { get; set; }

        [DataMember(Name = "focusSteps", Order = 2)]
        public List<string> FocusSteps { get; set; }

        [DataMember(Name = "attributeSteps", Order = 3)]
        public List<string> AttributeSteps { get; set; }

        [DataMember(Name = "perkIds", Order = 4)]
        public List<string> PerkIds { get; set; }
    }

    [DataContract]
    public sealed class PlanHistoryEntryDto
    {
        [DataMember(Name = "timestampHours", Order = 0)]
        public double TimestampHours { get; set; }

        [DataMember(Name = "actionKind", Order = 1)]
        public int ActionKind { get; set; }

        [DataMember(Name = "targetId", Order = 2)]
        public string TargetId { get; set; }

        [DataMember(Name = "beforeValue", Order = 3)]
        public int BeforeValue { get; set; }

        [DataMember(Name = "afterValue", Order = 4)]
        public int AfterValue { get; set; }

        [DataMember(Name = "reasonCode", Order = 5)]
        public int ReasonCode { get; set; }

        [DataMember(Name = "metricOrPrice", Order = 6)]
        public double MetricOrPrice { get; set; }
    }

    [DataContract]
    public sealed class HeroPlanStateStorageDto
    {
        [DataMember(Name = "version", Order = 0)]
        public int Version { get; set; }

        [DataMember(Name = "revision", Order = 1)]
        public long Revision { get; set; }

        [DataMember(Name = "plan", Order = 2)]
        public DevelopmentPlanDto Plan { get; set; }

        [DataMember(Name = "history", Order = 3)]
        public List<PlanHistoryEntryDto> History { get; set; }
    }

    [DataContract]
    public sealed class PlanStateMessageDto
    {
        [DataMember(Name = "version", Order = 0)]
        public int Version { get; set; }

        [DataMember(Name = "revision", Order = 1)]
        public long Revision { get; set; }

        [DataMember(Name = "plan", Order = 2)]
        public DevelopmentPlanDto Plan { get; set; }

        [DataMember(Name = "history", Order = 3)]
        public List<PlanHistoryEntryDto> History { get; set; }

        [DataMember(Name = "isCorrupted", Order = 4)]
        public bool IsCorrupted { get; set; }

        [DataMember(Name = "unknownIds", Order = 5)]
        public List<string> UnknownIds { get; set; }

        [DataMember(Name = "messageCode", Order = 6)]
        public string MessageCode { get; set; }

        [DataMember(Name = "messageArgs", Order = 7)]
        public Dictionary<string, string> MessageArgs { get; set; }
    }

    [DataContract]
    public sealed class PerkBonusDto
    {
        [DataMember(Name = "kind", Order = 0)]
        public int Kind { get; set; }

        [DataMember(Name = "targetId", Order = 1)]
        public string TargetId { get; set; }

        [DataMember(Name = "delta", Order = 2)]
        public int Delta { get; set; }
    }

    [DataContract]
    public sealed class ResetBranchQuoteDto
    {
        [DataMember(Name = "skillId", Order = 0)]
        public string SkillId { get; set; }

        [DataMember(Name = "skillLevel", Order = 1)]
        public int SkillLevel { get; set; }

        [DataMember(Name = "price", Order = 2)]
        public int Price { get; set; }

        [DataMember(Name = "ownedPerkIds", Order = 3)]
        public List<string> OwnedPerkIds { get; set; }

        [DataMember(Name = "conflictPerkIds", Order = 4)]
        public List<string> ConflictPerkIds { get; set; }

        [DataMember(Name = "removedBonuses", Order = 5)]
        public List<PerkBonusDto> RemovedBonuses { get; set; }

        [DataMember(Name = "regainedBonuses", Order = 6)]
        public List<PerkBonusDto> RegainedBonuses { get; set; }
    }

    [DataContract]
    public sealed class ResetExecutionResultDto
    {
        [DataMember(Name = "completedSkillIds", Order = 0)]
        public List<string> CompletedSkillIds { get; set; }

        [DataMember(Name = "paidGold", Order = 1)]
        public int PaidGold { get; set; }

        [DataMember(Name = "failedSkillId", Order = 2)]
        public string FailedSkillId { get; set; }

        [DataMember(Name = "errorCode", Order = 3)]
        public string ErrorCode { get; set; }
    }

    [DataContract]
    public sealed class ResetQuoteDto
    {
        [DataMember(Name = "quoteId", Order = 0)]
        public string QuoteId { get; set; }

        [DataMember(Name = "heroId", Order = 1)]
        public string HeroId { get; set; }

        [DataMember(Name = "expectedRevision", Order = 2)]
        public long ExpectedRevision { get; set; }

        [DataMember(Name = "branches", Order = 3)]
        public List<ResetBranchQuoteDto> Branches { get; set; }

        [DataMember(Name = "totalCost", Order = 4)]
        public int TotalCost { get; set; }

        [DataMember(Name = "payerGoldBefore", Order = 5)]
        public int PayerGoldBefore { get; set; }

        [DataMember(Name = "payerGoldAfter", Order = 6)]
        public int PayerGoldAfter { get; set; }

        [DataMember(Name = "hasEnoughGold", Order = 7)]
        public bool HasEnoughGold { get; set; }

        [DataMember(Name = "droppedPerkIds", Order = 8)]
        public List<string> DroppedPerkIds { get; set; }

        [DataMember(Name = "adjustedPlan", Order = 9)]
        public DevelopmentPlanDto AdjustedPlan { get; set; }

        [DataMember(Name = "messageCode", Order = 10)]
        public string MessageCode { get; set; }

        [DataMember(Name = "messageArgs", Order = 11)]
        public Dictionary<string, string> MessageArgs { get; set; }

        [DataMember(Name = "executionResult", Order = 12)]
        public ResetExecutionResultDto ExecutionResult { get; set; }
    }

    [DataContract]
    public sealed class TemplateExchangeDto
    {
        [DataMember(Name = "version", Order = 0)]
        public int Version { get; set; }

        [DataMember(Name = "kind", Order = 1)]
        public string Kind { get; set; }

        [DataMember(Name = "name", Order = 2)]
        public string Name { get; set; }

        [DataMember(Name = "skillId", Order = 3)]
        public string SkillId { get; set; }

        [DataMember(Name = "plan", Order = 4)]
        public DevelopmentPlanDto Plan { get; set; }
    }

    [DataContract]
    public sealed class LibraryEntryDto
    {
        [DataMember(Name = "id", Order = 0)]
        public string Id { get; set; }

        [DataMember(Name = "version", Order = 1)]
        public int Version { get; set; }

        [DataMember(Name = "kind", Order = 2)]
        public string Kind { get; set; }

        [DataMember(Name = "name", Order = 3)]
        public string Name { get; set; }

        [DataMember(Name = "skillId", Order = 4)]
        public string SkillId { get; set; }

        [DataMember(Name = "plan", Order = 5)]
        public DevelopmentPlanDto Plan { get; set; }
    }

    [DataContract]
    public sealed class TemplateLibraryFileDto
    {
        [DataMember(Name = "version", Order = 0)]
        public int Version { get; set; }

        [DataMember(Name = "entries", Order = 1)]
        public List<LibraryEntryDto> Entries { get; set; }
    }
}
