using System;
using System.Collections.Generic;

namespace HeroPlanner.Core.Models
{
    /// <summary>
    /// Immutable point-in-time snapshot of a hero's live character development state.
    /// </summary>
    public sealed class HeroSnapshot
    {
        private readonly Dictionary<string, int> _attributes;
        private readonly Dictionary<string, int> _focuses;
        private readonly Dictionary<string, int> _skillValues;
        private readonly HashSet<string> _ownedPerkIds;

        public HeroSnapshot(
            string heroId,
            string heroName,
            int level,
            int unspentAttributePoints,
            int unspentFocusPoints,
            int gold,
            IReadOnlyDictionary<string, int> attributes,
            IReadOnlyDictionary<string, int> focuses,
            IReadOnlyDictionary<string, int> skillValues,
            IEnumerable<string> ownedPerkIds,
            Func<string, int> requiredFocusPointsForSkill = null)
        {
            HeroId = heroId ?? string.Empty;
            HeroName = heroName ?? string.Empty;
            Level = level;
            UnspentAttributePoints = unspentAttributePoints;
            UnspentFocusPoints = unspentFocusPoints;
            Gold = gold;

            _attributes = CopyMap(attributes);
            _focuses = CopyMap(focuses);
            _skillValues = CopyMap(skillValues);
            _ownedPerkIds = new HashSet<string>(StringComparer.Ordinal);
            if (ownedPerkIds != null)
            {
                foreach (string perkId in ownedPerkIds)
                {
                    if (!string.IsNullOrEmpty(perkId))
                    {
                        _ownedPerkIds.Add(perkId);
                    }
                }
            }

            RequiredFocusPointsForSkill = requiredFocusPointsForSkill ?? (_ => 1);
        }

        public string HeroId { get; }

        public string HeroName { get; }

        public int Level { get; }

        public int UnspentAttributePoints { get; }

        public int UnspentFocusPoints { get; }

        public int Gold { get; }

        public IReadOnlyDictionary<string, int> Attributes => _attributes;

        public IReadOnlyDictionary<string, int> Focuses => _focuses;

        public IReadOnlyDictionary<string, int> SkillValues => _skillValues;

        public IReadOnlyCollection<string> OwnedPerkIds => _ownedPerkIds;

        public Func<string, int> RequiredFocusPointsForSkill { get; }

        public int GetAttribute(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId))
            {
                return 0;
            }

            return _attributes.TryGetValue(attributeId, out int value) ? value : 0;
        }

        public int GetFocus(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return 0;
            }

            return _focuses.TryGetValue(skillId, out int value) ? value : 0;
        }

        public int GetSkillValue(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return 0;
            }

            return _skillValues.TryGetValue(skillId, out int value) ? value : 0;
        }

        public bool HasPerk(string perkId)
        {
            return !string.IsNullOrEmpty(perkId) && _ownedPerkIds.Contains(perkId);
        }

        public int GetRequiredFocusPoints(string skillId)
        {
            int required = RequiredFocusPointsForSkill != null
                ? RequiredFocusPointsForSkill(skillId)
                : 1;
            return required > 0 ? required : 1;
        }

        public HeroSnapshot WithOverrides(
            IReadOnlyDictionary<string, int> attributes = null,
            IReadOnlyDictionary<string, int> focuses = null,
            IReadOnlyDictionary<string, int> skillValues = null,
            IEnumerable<string> ownedPerkIds = null,
            int? unspentAttributePoints = null,
            int? unspentFocusPoints = null,
            int? gold = null)
        {
            return new HeroSnapshot(
                HeroId,
                HeroName,
                Level,
                unspentAttributePoints ?? UnspentAttributePoints,
                unspentFocusPoints ?? UnspentFocusPoints,
                gold ?? Gold,
                attributes ?? _attributes,
                focuses ?? _focuses,
                skillValues ?? _skillValues,
                ownedPerkIds ?? _ownedPerkIds,
                RequiredFocusPointsForSkill);
        }

        private static Dictionary<string, int> CopyMap(IReadOnlyDictionary<string, int> source)
        {
            var copy = new Dictionary<string, int>(StringComparer.Ordinal);
            if (source != null)
            {
                foreach (var kvp in source)
                {
                    if (!string.IsNullOrEmpty(kvp.Key))
                    {
                        copy[kvp.Key] = kvp.Value;
                    }
                }
            }

            return copy;
        }
    }
}
