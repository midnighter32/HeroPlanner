namespace HeroPlanner.Core.Models
{
    public sealed class DevelopmentRules
    {
        public int MaxAttribute { get; set; } = 10;

        public int MaxFocusPerSkill { get; set; } = 5;

        public int AttributePointsAtStart { get; set; } = 15;

        public int FocusPointsAtStart { get; set; } = 5;

        public int FocusPointsPerLevel { get; set; } = 1;

        public int LevelsPerAttributePoint { get; set; } = 4;

        public int AttributeCount { get; set; } = 6;

        public DevelopmentRules Clone()
        {
            return new DevelopmentRules
            {
                MaxAttribute = MaxAttribute,
                MaxFocusPerSkill = MaxFocusPerSkill,
                AttributePointsAtStart = AttributePointsAtStart,
                FocusPointsAtStart = FocusPointsAtStart,
                FocusPointsPerLevel = FocusPointsPerLevel,
                LevelsPerAttributePoint = LevelsPerAttributePoint,
                AttributeCount = AttributeCount
            };
        }
    }
}
