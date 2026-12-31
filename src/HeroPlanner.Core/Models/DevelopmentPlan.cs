using System;
using System.Collections.Generic;

namespace HeroPlanner.Core.Models
{
    /// <summary>
    /// Declarative, absolute target plan for a hero or template.
    /// Never stores execution cursors, deltas over live stats, or paid reset permissions.
    /// </summary>
    public sealed class DevelopmentPlan
    {
        private List<string> _focusSteps = new List<string>();
        private List<string> _attributeSteps = new List<string>();
        private List<string> _perkIds = new List<string>();

        public SpendMode FocusMode { get; set; } = SpendMode.Ordered;

        public SpendMode AttributeMode { get; set; } = SpendMode.Ordered;

        /// <summary>
        /// Ordered queue of skill StringIds. Each occurrence represents +1 focus point above 0.
        /// Duplicates are intentional.
        /// </summary>
        public List<string> FocusSteps
        {
            get => _focusSteps;
            set => _focusSteps = value ?? new List<string>();
        }

        /// <summary>
        /// Ordered queue of attribute StringIds. Each occurrence represents +1 attribute point above base 1.
        /// Duplicates are intentional.
        /// </summary>
        public List<string> AttributeSteps
        {
            get => _attributeSteps;
            set => _attributeSteps = value ?? new List<string>();
        }

        /// <summary>
        /// Explicitly selected perk StringIds. Unselected perks are never chosen automatically.
        /// </summary>
        public List<string> PerkIds
        {
            get => _perkIds;
            set => _perkIds = value ?? new List<string>();
        }

        public bool IsEmpty =>
            _focusSteps.Count == 0 &&
            _attributeSteps.Count == 0 &&
            _perkIds.Count == 0;

        public DevelopmentPlan Clone()
        {
            return new DevelopmentPlan
            {
                FocusMode = FocusMode,
                AttributeMode = AttributeMode,
                FocusSteps = new List<string>(_focusSteps),
                AttributeSteps = new List<string>(_attributeSteps),
                PerkIds = new List<string>(_perkIds)
            };
        }

        public int GetFocusTarget(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < _focusSteps.Count; i++)
            {
                if (string.Equals(_focusSteps[i], skillId, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        public int GetAttributeTarget(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId))
            {
                return 1;
            }

            int count = 0;
            for (int i = 0; i < _attributeSteps.Count; i++)
            {
                if (string.Equals(_attributeSteps[i], attributeId, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return 1 + count;
        }

        public Dictionary<string, int> GetAllFocusTargets()
        {
            var targets = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _focusSteps.Count; i++)
            {
                string skillId = _focusSteps[i];
                if (string.IsNullOrEmpty(skillId))
                {
                    continue;
                }

                targets.TryGetValue(skillId, out int current);
                targets[skillId] = current + 1;
            }

            return targets;
        }

        public Dictionary<string, int> GetAllAttributeTargets()
        {
            var targets = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _attributeSteps.Count; i++)
            {
                string attrId = _attributeSteps[i];
                if (string.IsNullOrEmpty(attrId))
                {
                    continue;
                }

                if (targets.TryGetValue(attrId, out int current))
                {
                    targets[attrId] = current + 1;
                }
                else
                {
                    targets[attrId] = 2;
                }
            }

            return targets;
        }

        public Dictionary<string, int> GetAllAttributeTargets(IEnumerable<string> attributeIds)
        {
            var targets = new Dictionary<string, int>(StringComparer.Ordinal);
            if (attributeIds != null)
            {
                foreach (string attrId in attributeIds)
                {
                    if (!string.IsNullOrEmpty(attrId) && !targets.ContainsKey(attrId))
                    {
                        targets[attrId] = 1;
                    }
                }
            }

            for (int i = 0; i < _attributeSteps.Count; i++)
            {
                string attrId = _attributeSteps[i];
                if (string.IsNullOrEmpty(attrId))
                {
                    continue;
                }

                if (targets.TryGetValue(attrId, out int current))
                {
                    targets[attrId] = current + 1;
                }
                else
                {
                    targets[attrId] = 2;
                }
            }

            return targets;
        }

        public void AddFocusStep(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                throw new ArgumentException("Skill ID cannot be null or empty.", nameof(skillId));
            }

            _focusSteps.Add(skillId);
        }

        public void AddAttributeStep(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId))
            {
                throw new ArgumentException("Attribute ID cannot be null or empty.", nameof(attributeId));
            }

            _attributeSteps.Add(attributeId);
        }

        public bool RemoveLastFocusStep(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return false;
            }

            for (int i = _focusSteps.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_focusSteps[i], skillId, StringComparison.Ordinal))
                {
                    _focusSteps.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public bool RemoveLastAttributeStep(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId))
            {
                return false;
            }

            for (int i = _attributeSteps.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_attributeSteps[i], attributeId, StringComparison.Ordinal))
                {
                    _attributeSteps.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public bool MoveFocusStep(int fromIndex, int toIndex)
        {
            return MoveStep(_focusSteps, fromIndex, toIndex);
        }

        public bool MoveAttributeStep(int fromIndex, int toIndex)
        {
            return MoveStep(_attributeSteps, fromIndex, toIndex);
        }

        public bool RemoveFocusStepAt(int index)
        {
            return RemoveStepAt(_focusSteps, index);
        }

        public bool RemoveAttributeStepAt(int index)
        {
            return RemoveStepAt(_attributeSteps, index);
        }

        public bool HasPerk(string perkId)
        {
            if (string.IsNullOrEmpty(perkId))
            {
                return false;
            }

            for (int i = 0; i < _perkIds.Count; i++)
            {
                if (string.Equals(_perkIds[i], perkId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public bool ContentEquals(DevelopmentPlan other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }

            if (other == null ||
                FocusMode != other.FocusMode ||
                AttributeMode != other.AttributeMode ||
                _focusSteps.Count != other._focusSteps.Count ||
                _attributeSteps.Count != other._attributeSteps.Count)
            {
                return false;
            }

            for (int i = 0; i < _focusSteps.Count; i++)
            {
                if (!string.Equals(_focusSteps[i], other._focusSteps[i], StringComparison.Ordinal))
                {
                    return false;
                }
            }

            for (int i = 0; i < _attributeSteps.Count; i++)
            {
                if (!string.Equals(_attributeSteps[i], other._attributeSteps[i], StringComparison.Ordinal))
                {
                    return false;
                }
            }

            var thisPerks = new HashSet<string>(_perkIds, StringComparer.Ordinal);
            var otherPerks = new HashSet<string>(other._perkIds, StringComparer.Ordinal);
            return thisPerks.SetEquals(otherPerks);
        }

        private static bool MoveStep(List<string> steps, int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= steps.Count ||
                toIndex < 0 || toIndex >= steps.Count ||
                fromIndex == toIndex)
            {
                return false;
            }

            string item = steps[fromIndex];
            steps.RemoveAt(fromIndex);
            steps.Insert(toIndex, item);
            return true;
        }

        private static bool RemoveStepAt(List<string> steps, int index)
        {
            if (index < 0 || index >= steps.Count)
            {
                return false;
            }

            steps.RemoveAt(index);
            return true;
        }
    }
}
