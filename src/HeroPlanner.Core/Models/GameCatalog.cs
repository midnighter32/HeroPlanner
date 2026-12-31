using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroPlanner.Core.Models
{
    public sealed class AttributeDefinition
    {
        public AttributeDefinition(string id, string displayName, string abbreviation, int displayOrder)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("Attribute ID cannot be null or empty.", nameof(id));
            }

            Id = id;
            DisplayName = displayName ?? id;
            Abbreviation = abbreviation ?? id;
            DisplayOrder = displayOrder;
        }

        public string Id { get; }

        public string DisplayName { get; }

        public string Abbreviation { get; }

        public int DisplayOrder { get; }
    }

    public sealed class SkillDefinition
    {
        public SkillDefinition(string id, string displayName, IReadOnlyList<string> attributeIds, int displayOrder)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("Skill ID cannot be null or empty.", nameof(id));
            }

            Id = id;
            DisplayName = displayName ?? id;
            AttributeIds = attributeIds == null
                ? Array.Empty<string>()
                : attributeIds.Where(a => !string.IsNullOrEmpty(a)).ToArray();
            DisplayOrder = displayOrder;
        }

        public string Id { get; }

        public string DisplayName { get; }

        /// <summary>
        /// All governing character attributes for this skill (supports multi-attribute skills).
        /// </summary>
        public IReadOnlyList<string> AttributeIds { get; }

        public int DisplayOrder { get; }
    }

    public enum PerkBonusKind
    {
        Attribute = 0,
        Focus = 1
    }

    public sealed class PerkBonusEffect
    {
        public PerkBonusEffect(PerkBonusKind kind, string targetId, int delta)
        {
            if (string.IsNullOrEmpty(targetId))
            {
                throw new ArgumentException("Bonus target ID cannot be null or empty.", nameof(targetId));
            }

            Kind = kind;
            TargetId = targetId;
            Delta = delta;
        }

        public PerkBonusKind Kind { get; }

        public string TargetId { get; }

        public int Delta { get; }
    }

    public sealed class PerkDefinition
    {
        public PerkDefinition(
            string id,
            string skillId,
            string displayName,
            float requiredSkillValue,
            string alternativePerkId,
            int rowSlot,
            IReadOnlyList<PerkBonusEffect> permanentBonuses = null,
            string description = null)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("Perk ID cannot be null or empty.", nameof(id));
            }

            if (string.IsNullOrEmpty(skillId))
            {
                throw new ArgumentException("Skill ID cannot be null or empty.", nameof(skillId));
            }

            Id = id;
            SkillId = skillId;
            DisplayName = displayName ?? id;
            Description = description ?? string.Empty;
            RequiredSkillValue = requiredSkillValue;
            AlternativePerkId = string.IsNullOrEmpty(alternativePerkId) ? null : alternativePerkId;
            RowSlot = rowSlot;
            PermanentBonuses = permanentBonuses == null || permanentBonuses.Count == 0
                ? Array.Empty<PerkBonusEffect>()
                : permanentBonuses.Where(b => b != null).ToArray();
        }

        public string Id { get; }

        public string SkillId { get; }

        public string DisplayName { get; }

        public string Description { get; }

        public float RequiredSkillValue { get; }

        public int RequiredSkillLevel => (int)Math.Ceiling(RequiredSkillValue);

        public string AlternativePerkId { get; }

        public bool HasAlternative => !string.IsNullOrEmpty(AlternativePerkId);

        /// <summary>
        /// 0 = single or top alternative (AlternativeType 0 or 1); 1 = bottom alternative (AlternativeType 2).
        /// </summary>
        public int RowSlot { get; }

        public IReadOnlyList<PerkBonusEffect> PermanentBonuses { get; }

        public PerkDefinition WithPermanentBonuses(IReadOnlyList<PerkBonusEffect> permanentBonuses)
        {
            return new PerkDefinition(
                Id,
                SkillId,
                DisplayName,
                RequiredSkillValue,
                AlternativePerkId,
                RowSlot,
                permanentBonuses,
                Description);
        }
    }

    public sealed class GameCatalog
    {
        private readonly Dictionary<string, AttributeDefinition> _attributesById;
        private readonly Dictionary<string, SkillDefinition> _skillsById;
        private readonly Dictionary<string, PerkDefinition> _perksById;
        private readonly Dictionary<string, IReadOnlyList<PerkDefinition>> _perksBySkillId;
        private readonly Dictionary<string, IReadOnlyList<SkillDefinition>> _skillsByAttributeId;
        private readonly IReadOnlyList<PerkDefinition> _knownBonusPerks;

        public GameCatalog(
            IEnumerable<AttributeDefinition> attributes,
            IEnumerable<SkillDefinition> skills,
            IEnumerable<PerkDefinition> perks,
            DevelopmentRules rules = null)
        {
            var orderedAttributes = (attributes ?? Enumerable.Empty<AttributeDefinition>())
                .Where(a => a != null)
                .OrderBy(a => a.DisplayOrder)
                .ThenBy(a => a.Id, StringComparer.Ordinal)
                .ToArray();

            var orderedSkills = (skills ?? Enumerable.Empty<SkillDefinition>())
                .Where(s => s != null)
                .OrderBy(s => s.DisplayOrder)
                .ThenBy(s => s.Id, StringComparer.Ordinal)
                .ToArray();

            _attributesById = new Dictionary<string, AttributeDefinition>(StringComparer.Ordinal);
            foreach (var attr in orderedAttributes)
            {
                _attributesById[attr.Id] = attr;
            }

            _skillsById = new Dictionary<string, SkillDefinition>(StringComparer.Ordinal);
            foreach (var skill in orderedSkills)
            {
                _skillsById[skill.Id] = skill;
            }

            var orderedPerks = (perks ?? Enumerable.Empty<PerkDefinition>())
                .Where(p => p != null)
                .OrderBy(p => _skillsById.TryGetValue(p.SkillId, out var sk) ? sk.DisplayOrder : int.MaxValue)
                .ThenBy(p => p.SkillId, StringComparer.Ordinal)
                .ThenBy(p => p.RequiredSkillValue)
                .ThenBy(p => p.RowSlot)
                .ThenBy(p => p.Id, StringComparer.Ordinal)
                .ToArray();

            _perksById = new Dictionary<string, PerkDefinition>(StringComparer.Ordinal);
            foreach (var perk in orderedPerks)
            {
                _perksById[perk.Id] = perk;
            }

            _perksBySkillId = new Dictionary<string, IReadOnlyList<PerkDefinition>>(StringComparer.Ordinal);
            foreach (var group in orderedPerks.GroupBy(p => p.SkillId, StringComparer.Ordinal))
            {
                _perksBySkillId[group.Key] = group
                    .OrderBy(p => p.RequiredSkillValue)
                    .ThenBy(p => p.RowSlot)
                    .ThenBy(p => p.Id, StringComparer.Ordinal)
                    .ToArray();
            }

            _skillsByAttributeId = new Dictionary<string, IReadOnlyList<SkillDefinition>>(StringComparer.Ordinal);
            foreach (var attr in orderedAttributes)
            {
                _skillsByAttributeId[attr.Id] = orderedSkills
                    .Where(s => s.AttributeIds.Contains(attr.Id, StringComparer.Ordinal))
                    .ToArray();
            }

            _knownBonusPerks = orderedPerks
                .Where(p => p.PermanentBonuses.Count > 0)
                .ToArray();

            Attributes = orderedAttributes;
            Skills = orderedSkills;
            Perks = orderedPerks;

            var clonedRules = rules?.Clone() ?? new DevelopmentRules { AttributeCount = orderedAttributes.Length };
            if (clonedRules.AttributeCount <= 0 && orderedAttributes.Length > 0)
            {
                clonedRules.AttributeCount = orderedAttributes.Length;
            }

            Rules = clonedRules;
        }

        public DevelopmentRules Rules { get; }

        public IReadOnlyList<AttributeDefinition> Attributes { get; }

        public IReadOnlyList<SkillDefinition> Skills { get; }

        public IReadOnlyList<PerkDefinition> Perks { get; }

        public IReadOnlyList<PerkDefinition> KnownBonusPerks => _knownBonusPerks;

        public AttributeDefinition GetAttribute(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            _attributesById.TryGetValue(id, out var attribute);
            return attribute;
        }

        public SkillDefinition GetSkill(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            _skillsById.TryGetValue(id, out var skill);
            return skill;
        }

        public PerkDefinition GetPerk(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            _perksById.TryGetValue(id, out var perk);
            return perk;
        }

        public bool ContainsAttribute(string id)
        {
            return !string.IsNullOrEmpty(id) && _attributesById.ContainsKey(id);
        }

        public bool ContainsSkill(string id)
        {
            return !string.IsNullOrEmpty(id) && _skillsById.ContainsKey(id);
        }

        public bool ContainsPerk(string id)
        {
            return !string.IsNullOrEmpty(id) && _perksById.ContainsKey(id);
        }

        public IReadOnlyList<PerkDefinition> GetPerksForSkill(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return Array.Empty<PerkDefinition>();
            }

            return _perksBySkillId.TryGetValue(skillId, out var perks)
                ? perks
                : Array.Empty<PerkDefinition>();
        }

        public IReadOnlyList<SkillDefinition> GetSkillsForAttribute(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId))
            {
                return Array.Empty<SkillDefinition>();
            }

            return _skillsByAttributeId.TryGetValue(attributeId, out var skills)
                ? skills
                : Array.Empty<SkillDefinition>();
        }

        /// <summary>
        /// Returns a new GameCatalog with additional permanent bonus effects registered onto matching perks.
        /// Used by the game adapter to attach bonuses resolved directly from DefaultPerks without hardcoding StringIds.
        /// </summary>
        public GameCatalog WithPerkBonuses(IReadOnlyDictionary<string, IReadOnlyList<PerkBonusEffect>> bonusesByPerkId)
        {
            if (bonusesByPerkId == null || bonusesByPerkId.Count == 0)
            {
                return this;
            }

            var updatedPerks = new List<PerkDefinition>(Perks.Count);
            foreach (var perk in Perks)
            {
                if (bonusesByPerkId.TryGetValue(perk.Id, out var extraBonuses) &&
                    extraBonuses != null &&
                    extraBonuses.Count > 0)
                {
                    var merged = new List<PerkBonusEffect>(perk.PermanentBonuses.Count + extraBonuses.Count);
                    merged.AddRange(perk.PermanentBonuses);
                    merged.AddRange(extraBonuses.Where(b => b != null));
                    updatedPerks.Add(perk.WithPermanentBonuses(merged));
                }
                else
                {
                    updatedPerks.Add(perk);
                }
            }

            return new GameCatalog(Attributes, Skills, updatedPerks, Rules);
        }

        /// <summary>
        /// Helper to build the standard Bannerlord permanent bonus perk map using live StringIds resolved by the host adapter.
        /// </summary>
        public static Dictionary<string, IReadOnlyList<PerkBonusEffect>> CreateStandardPermanentBonusMap(
            string vigorAttributeId,
            string controlAttributeId,
            string enduranceAttributeId,
            string oneHandedSkillId,
            string twoHandedSkillId,
            string vigorousSmithPerkId = null,
            string athleticsStrongPerkId = null,
            string strongSmithPerkId = null,
            string athleticsSteadyPerkId = null,
            string enduringSmithPerkId = null,
            string athleticsDurablePerkId = null,
            string weaponMasterSmithPerkId = null)
        {
            var map = new Dictionary<string, IReadOnlyList<PerkBonusEffect>>(StringComparer.Ordinal);

            void Register(string perkId, params PerkBonusEffect[] effects)
            {
                if (string.IsNullOrEmpty(perkId) || effects == null || effects.Length == 0)
                {
                    return;
                }

                map[perkId] = effects;
            }

            if (!string.IsNullOrEmpty(vigorAttributeId))
            {
                Register(vigorousSmithPerkId, new PerkBonusEffect(PerkBonusKind.Attribute, vigorAttributeId, 1));
                Register(athleticsStrongPerkId, new PerkBonusEffect(PerkBonusKind.Attribute, vigorAttributeId, 1));
            }

            if (!string.IsNullOrEmpty(controlAttributeId))
            {
                Register(strongSmithPerkId, new PerkBonusEffect(PerkBonusKind.Attribute, controlAttributeId, 1));
                Register(athleticsSteadyPerkId, new PerkBonusEffect(PerkBonusKind.Attribute, controlAttributeId, 1));
            }

            if (!string.IsNullOrEmpty(enduranceAttributeId))
            {
                Register(enduringSmithPerkId, new PerkBonusEffect(PerkBonusKind.Attribute, enduranceAttributeId, 1));
                Register(athleticsDurablePerkId, new PerkBonusEffect(PerkBonusKind.Attribute, enduranceAttributeId, 1));
            }

            if (!string.IsNullOrEmpty(weaponMasterSmithPerkId))
            {
                var effects = new List<PerkBonusEffect>(2);
                if (!string.IsNullOrEmpty(oneHandedSkillId))
                {
                    effects.Add(new PerkBonusEffect(PerkBonusKind.Focus, oneHandedSkillId, 1));
                }

                if (!string.IsNullOrEmpty(twoHandedSkillId))
                {
                    effects.Add(new PerkBonusEffect(PerkBonusKind.Focus, twoHandedSkillId, 1));
                }

                if (effects.Count > 0)
                {
                    map[weaponMasterSmithPerkId] = effects.ToArray();
                }
            }

            return map;
        }
    }
}
