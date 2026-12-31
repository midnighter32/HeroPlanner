using System;
using System.Collections.Generic;

namespace HeroPlanner.Core.Models
{
    /// <summary>
    /// Authoritative plan state attached to a specific hero.
    /// Revision is preserved even when Plan is removed (null) to guard against stale saves.
    /// </summary>
    public sealed class HeroPlanState
    {
        public const int MaxHistoryEntries = 30;

        private List<PlanHistoryEntry> _history = new List<PlanHistoryEntry>();

        public long Revision { get; set; }

        public DevelopmentPlan Plan { get; set; }

        /// <summary>
        /// Ring buffer of up to 30 most recent successful actions, stored oldest-to-newest.
        /// </summary>
        public List<PlanHistoryEntry> History
        {
            get => _history;
            set
            {
                _history = value ?? new List<PlanHistoryEntry>();
                TrimHistory();
            }
        }

        /// <summary>
        /// True when a saved record was malformed or had an unknown schema version.
        /// Kept raw without executing any spends until explicitly replaced or removed.
        /// </summary>
        public bool IsCorrupted { get; set; }

        public string RawCorruptedJson { get; set; }

        public void AddHistoryEntry(PlanHistoryEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            _history.Add(entry.Clone());
            TrimHistory();
        }

        public void TrimHistory()
        {
            if (_history.Count > MaxHistoryEntries)
            {
                int overflow = _history.Count - MaxHistoryEntries;
                _history.RemoveRange(0, overflow);
            }
        }

        public IReadOnlyList<PlanHistoryEntry> GetHistoryNewestFirst()
        {
            var result = new List<PlanHistoryEntry>(_history.Count);
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                result.Add(_history[i].Clone());
            }

            return result;
        }

        public HeroPlanState Clone()
        {
            var clonedHistory = new List<PlanHistoryEntry>(_history.Count);
            for (int i = 0; i < _history.Count; i++)
            {
                clonedHistory.Add(_history[i].Clone());
            }

            return new HeroPlanState
            {
                Revision = Revision,
                Plan = Plan?.Clone(),
                History = clonedHistory,
                IsCorrupted = IsCorrupted,
                RawCorruptedJson = RawCorruptedJson
            };
        }
    }
}
