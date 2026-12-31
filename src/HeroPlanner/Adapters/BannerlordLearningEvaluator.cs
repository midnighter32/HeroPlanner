using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;

namespace HeroPlanner.Adapters
{
    /// <summary>
    /// Pure read-only attribute container passed to Bannerlord's CharacterDevelopmentModel
    /// so learning rates and limits are evaluated with zero mutation of any Hero.
    /// </summary>
    public sealed class ProjectedAttributeOwner : IReadOnlyPropertyOwner<CharacterAttribute>
    {
        private readonly Dictionary<CharacterAttribute, int> _values;

        public ProjectedAttributeOwner(Dictionary<CharacterAttribute, int> values)
        {
            _values = values ?? new Dictionary<CharacterAttribute, int>();
        }

        public int GetPropertyValue(CharacterAttribute attribute)
        {
            if (attribute == null)
            {
                return 0;
            }

            return _values.TryGetValue(attribute, out int value) ? value : 0;
        }

        public bool HasProperty(CharacterAttribute attribute)
        {
            return attribute != null && _values.ContainsKey(attribute);
        }
    }

    public sealed class BannerlordLearningEvaluator : ILearningRateEvaluator
    {
        private readonly Dictionary<string, CharacterAttribute> _attributesById;
        private readonly Dictionary<string, SkillObject> _skillsById;

        public BannerlordLearningEvaluator()
        {
            _attributesById = new Dictionary<string, CharacterAttribute>(StringComparer.Ordinal);
            _skillsById = new Dictionary<string, SkillObject>(StringComparer.Ordinal);
            RefreshLookupTables();
        }

        public float CalculateLearningRate(
            IReadOnlyDictionary<string, int> attributeValues,
            int focusValue,
            int skillLevel,
            string skillId)
        {
            CharacterDevelopmentModel model = TaleWorlds.CampaignSystem.Campaign.Current?.Models?.CharacterDevelopmentModel;
            if (model == null || string.IsNullOrEmpty(skillId))
            {
                return 0f;
            }

            SkillObject skill = ResolveSkill(skillId);
            if (skill == null || skill.Attributes == null || skill.Attributes.Length == 0)
            {
                return 0f;
            }

            var owner = BuildOwner(attributeValues);
            return model.CalculateLearningRate(owner, focusValue, skillLevel, skill, includeDescriptions: false).ResultNumber;
        }

        public float CalculateLearningLimit(
            IReadOnlyDictionary<string, int> attributeValues,
            int focusValue,
            string skillId)
        {
            CharacterDevelopmentModel model = TaleWorlds.CampaignSystem.Campaign.Current?.Models?.CharacterDevelopmentModel;
            if (model == null || string.IsNullOrEmpty(skillId))
            {
                return 0f;
            }

            SkillObject skill = ResolveSkill(skillId);
            if (skill == null || skill.Attributes == null || skill.Attributes.Length == 0)
            {
                return 0f;
            }

            var owner = BuildOwner(attributeValues);
            return model.CalculateLearningLimit(owner, focusValue, skill, includeDescriptions: false).ResultNumber;
        }

        private ProjectedAttributeOwner BuildOwner(IReadOnlyDictionary<string, int> attributeValues)
        {
            if (_attributesById.Count == 0)
            {
                RefreshLookupTables();
            }

            var map = new Dictionary<CharacterAttribute, int>(_attributesById.Count);
            if (attributeValues != null)
            {
                foreach (var kvp in attributeValues)
                {
                    if (!string.IsNullOrEmpty(kvp.Key) && _attributesById.TryGetValue(kvp.Key, out var attr))
                    {
                        map[attr] = kvp.Value;
                    }
                }
            }

            return new ProjectedAttributeOwner(map);
        }

        private SkillObject ResolveSkill(string skillId)
        {
            if (_skillsById.TryGetValue(skillId, out var skill))
            {
                return skill;
            }

            RefreshLookupTables();
            _skillsById.TryGetValue(skillId, out skill);
            return skill;
        }

        private void RefreshLookupTables()
        {
            var attrs = Attributes.All;
            if (attrs != null)
            {
                for (int i = 0; i < attrs.Count; i++)
                {
                    var attr = attrs[i];
                    if (attr != null && !string.IsNullOrEmpty(attr.StringId))
                    {
                        _attributesById[attr.StringId] = attr;
                    }
                }
            }

            var skills = Skills.All;
            if (skills != null)
            {
                for (int i = 0; i < skills.Count; i++)
                {
                    var skill = skills[i];
                    if (skill != null && !string.IsNullOrEmpty(skill.StringId))
                    {
                        _skillsById[skill.StringId] = skill;
                    }
                }
            }
        }
    }
}
