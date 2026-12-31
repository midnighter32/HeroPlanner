using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;

namespace HeroPlanner.Core.Serialization
{
    /// <summary>
    /// Strict UTF-8 JSON serialization using DataContractJsonSerializer with known DTO types only
    /// and EmitTypeInformation.Never.
    /// </summary>
    public static class HeroPlanJson
    {
        public const int CurrentSchemaVersion = 1;

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        private static readonly DataContractJsonSerializerSettings SerializerSettings =
            new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true,
                EmitTypeInformation = EmitTypeInformation.Never
            };

        public static string SerializePlan(DevelopmentPlan plan)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            return SerializeObject(ToDto(plan));
        }

        public static bool TryDeserializePlan(string json, out DevelopmentPlan plan, out string errorCode)
        {
            plan = null;
            errorCode = null;

            if (!TryDeserializeObject(json, out DevelopmentPlanDto dto))
            {
                errorCode = PlanMessageCodes.ErrPlanJsonInvalid;
                return false;
            }

            if (!TryFromDto(dto, out plan, out errorCode))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Serializes a HeroPlanState for Campaign SyncData storage.
        /// Corrupted/unknown records are preserved verbatim until explicitly replaced or removed.
        /// </summary>
        public static string SerializeHeroState(HeroPlanState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (state.IsCorrupted && state.RawCorruptedJson != null)
            {
                return state.RawCorruptedJson;
            }

            var dto = new HeroPlanStateStorageDto
            {
                Version = CurrentSchemaVersion,
                Revision = state.Revision,
                Plan = state.Plan == null ? null : ToDto(state.Plan),
                History = ToHistoryDtoList(state.History)
            };

            return SerializeObject(dto);
        }

        /// <summary>
        /// Deserializes a HeroPlanState from Campaign SyncData storage.
        /// Any malformed JSON, unknown version, or invalid enum values returns a corrupted state
        /// preserving RawCorruptedJson verbatim without executing any spends.
        /// </summary>
        public static HeroPlanState DeserializeHeroState(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateCorruptedState(json);
            }

            if (!TryDeserializeObject(json, out HeroPlanStateStorageDto dto) ||
                dto.Version != CurrentSchemaVersion ||
                dto.Revision < 0)
            {
                return CreateCorruptedState(json);
            }

            DevelopmentPlan plan = null;
            if (dto.Plan != null)
            {
                if (!TryFromDto(dto.Plan, out plan, out _))
                {
                    return CreateCorruptedState(json);
                }
            }

            if (!TryFromHistoryDtoList(dto.History, out var history))
            {
                return CreateCorruptedState(json);
            }

            var state = new HeroPlanState
            {
                Revision = dto.Revision,
                Plan = plan,
                History = history,
                IsCorrupted = false,
                RawCorruptedJson = null
            };
            state.TrimHistory();
            return state;
        }

        public static string SerializeStateMessage(PlanStateMessageDto dto)
        {
            if (dto == null)
            {
                throw new ArgumentNullException(nameof(dto));
            }

            return SerializeObject(dto);
        }

        public static bool TryDeserializeStateMessage(string json, out PlanStateMessageDto dto)
        {
            return TryDeserializeObject(json, out dto);
        }

        public static string SerializeResetQuote(ResetQuoteDto dto)
        {
            if (dto == null)
            {
                throw new ArgumentNullException(nameof(dto));
            }

            return SerializeObject(dto);
        }

        public static bool TryDeserializeResetQuote(string json, out ResetQuoteDto dto)
        {
            return TryDeserializeObject(json, out dto);
        }

        public static string SerializeTemplateExchange(TemplateExchangeDto dto)
        {
            if (dto == null)
            {
                throw new ArgumentNullException(nameof(dto));
            }

            return SerializeObject(dto);
        }

        public static bool TryDeserializeTemplateExchange(string json, out TemplateExchangeDto dto)
        {
            return TryDeserializeObject(json, out dto);
        }

        public static string SerializeLibraryFile(TemplateLibraryFileDto dto)
        {
            if (dto == null)
            {
                throw new ArgumentNullException(nameof(dto));
            }

            return SerializeObject(dto);
        }

        public static bool TryDeserializeLibraryFile(string json, out TemplateLibraryFileDto dto)
        {
            return TryDeserializeObject(json, out dto);
        }

        public static DevelopmentPlanDto ToDto(DevelopmentPlan plan)
        {
            if (plan == null)
            {
                return null;
            }

            return new DevelopmentPlanDto
            {
                FocusMode = (int)plan.FocusMode,
                AttributeMode = (int)plan.AttributeMode,
                FocusSteps = new List<string>(plan.FocusSteps),
                AttributeSteps = new List<string>(plan.AttributeSteps),
                PerkIds = new List<string>(plan.PerkIds)
            };
        }

        public static bool TryFromDto(DevelopmentPlanDto dto, out DevelopmentPlan plan, out string errorCode)
        {
            plan = null;
            errorCode = null;

            if (dto == null)
            {
                errorCode = PlanMessageCodes.ErrPlanNull;
                return false;
            }

            if (!Enum.IsDefined(typeof(SpendMode), dto.FocusMode) ||
                !Enum.IsDefined(typeof(SpendMode), dto.AttributeMode))
            {
                errorCode = PlanMessageCodes.ErrInvalidSpendMode;
                return false;
            }

            plan = new DevelopmentPlan
            {
                FocusMode = (SpendMode)dto.FocusMode,
                AttributeMode = (SpendMode)dto.AttributeMode,
                FocusSteps = dto.FocusSteps != null ? new List<string>(dto.FocusSteps) : new List<string>(),
                AttributeSteps = dto.AttributeSteps != null ? new List<string>(dto.AttributeSteps) : new List<string>(),
                PerkIds = dto.PerkIds != null ? new List<string>(dto.PerkIds) : new List<string>()
            };

            return true;
        }

        public static PlanHistoryEntryDto ToDto(PlanHistoryEntry entry)
        {
            if (entry == null)
            {
                return null;
            }

            return new PlanHistoryEntryDto
            {
                TimestampHours = entry.TimestampHours,
                ActionKind = (int)entry.ActionKind,
                TargetId = entry.TargetId ?? string.Empty,
                BeforeValue = entry.BeforeValue,
                AfterValue = entry.AfterValue,
                ReasonCode = (int)entry.ReasonCode,
                MetricOrPrice = entry.MetricOrPrice
            };
        }

        public static List<PlanHistoryEntryDto> ToHistoryDtoList(IReadOnlyList<PlanHistoryEntry> entries)
        {
            var result = new List<PlanHistoryEntryDto>(entries?.Count ?? 0);
            if (entries == null)
            {
                return result;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null)
                {
                    result.Add(ToDto(entries[i]));
                }
            }

            return result;
        }

        public static bool TryFromHistoryDtoList(
            IReadOnlyList<PlanHistoryEntryDto> dtos,
            out List<PlanHistoryEntry> entries)
        {
            entries = new List<PlanHistoryEntry>(dtos?.Count ?? 0);
            if (dtos == null)
            {
                return true;
            }

            for (int i = 0; i < dtos.Count; i++)
            {
                var dto = dtos[i];
                if (dto == null ||
                    !Enum.IsDefined(typeof(HistoryActionKind), dto.ActionKind) ||
                    !Enum.IsDefined(typeof(HistoryReasonCode), dto.ReasonCode))
                {
                    entries = null;
                    return false;
                }

                entries.Add(new PlanHistoryEntry
                {
                    TimestampHours = dto.TimestampHours,
                    ActionKind = (HistoryActionKind)dto.ActionKind,
                    TargetId = dto.TargetId ?? string.Empty,
                    BeforeValue = dto.BeforeValue,
                    AfterValue = dto.AfterValue,
                    ReasonCode = (HistoryReasonCode)dto.ReasonCode,
                    MetricOrPrice = dto.MetricOrPrice
                });
            }

            return true;
        }

        public static PlanStateMessageDto ToStateMessageDto(
            HeroPlanState state,
            GameCatalog catalog = null,
            string messageCode = null,
            IReadOnlyDictionary<string, string> messageArgs = null)
        {
            if (state == null)
            {
                return null;
            }

            List<string> unknownIds = new List<string>();
            if (!state.IsCorrupted && state.Plan != null && catalog != null)
            {
                var unknown = PlanValidator.FindUnknownIds(state.Plan, catalog);
                if (unknown.HasAny)
                {
                    unknownIds.AddRange(unknown.AllIds);
                }
            }

            return new PlanStateMessageDto
            {
                Version = CurrentSchemaVersion,
                Revision = state.Revision,
                Plan = state.IsCorrupted || state.Plan == null ? null : ToDto(state.Plan),
                History = ToHistoryDtoList(state.History),
                IsCorrupted = state.IsCorrupted,
                UnknownIds = unknownIds,
                MessageCode = messageCode,
                MessageArgs = CopyStringDictionary(messageArgs)
            };
        }

        public static HeroPlanState FromStateMessageDto(PlanStateMessageDto dto)
        {
            if (dto == null)
            {
                return null;
            }

            DevelopmentPlan plan = null;
            if (!dto.IsCorrupted && dto.Plan != null)
            {
                TryFromDto(dto.Plan, out plan, out _);
            }

            if (!TryFromHistoryDtoList(dto.History, out var history))
            {
                history = new List<PlanHistoryEntry>();
            }

            var state = new HeroPlanState
            {
                Revision = dto.Revision,
                Plan = plan,
                History = history,
                IsCorrupted = dto.IsCorrupted,
                RawCorruptedJson = null
            };
            state.TrimHistory();
            return state;
        }

        public static ResetQuoteDto ToResetQuoteDto(
            string quoteId,
            string heroId,
            long expectedRevision,
            ResetQuote quote,
            string messageCode = null,
            IReadOnlyDictionary<string, string> messageArgs = null,
            ResetExecutionResultDto executionResult = null)
        {
            if (quote == null)
            {
                return null;
            }

            var branches = new List<ResetBranchQuoteDto>(quote.Branches.Count);
            for (int i = 0; i < quote.Branches.Count; i++)
            {
                var b = quote.Branches[i];
                branches.Add(new ResetBranchQuoteDto
                {
                    SkillId = b.SkillId,
                    SkillLevel = b.SkillLevel,
                    Price = b.Price,
                    OwnedPerkIds = new List<string>(b.OwnedPerkIds),
                    ConflictPerkIds = new List<string>(b.ConflictPerkIds),
                    RemovedBonuses = ToBonusDtoList(b.RemovedBonuses),
                    RegainedBonuses = ToBonusDtoList(b.RegainedBonuses)
                });
            }

            return new ResetQuoteDto
            {
                QuoteId = quoteId ?? string.Empty,
                HeroId = heroId ?? string.Empty,
                ExpectedRevision = expectedRevision,
                Branches = branches,
                TotalCost = quote.TotalCost,
                PayerGoldBefore = quote.PayerGoldBefore,
                PayerGoldAfter = quote.PayerGoldAfter,
                HasEnoughGold = quote.HasEnoughGold,
                DroppedPerkIds = new List<string>(quote.DroppedPerkIds),
                AdjustedPlan = ToDto(quote.AdjustedPlan),
                MessageCode = messageCode,
                MessageArgs = CopyStringDictionary(messageArgs),
                ExecutionResult = executionResult
            };
        }

        private static Dictionary<string, string> CopyStringDictionary(IReadOnlyDictionary<string, string> source)
        {
            if (source == null)
            {
                return null;
            }

            var copy = new Dictionary<string, string>(source.Count, StringComparer.Ordinal);
            foreach (var kvp in source)
            {
                copy[kvp.Key] = kvp.Value;
            }

            return copy;
        }

        private static List<PerkBonusDto> ToBonusDtoList(IReadOnlyList<PerkBonusEffect> bonuses)
        {
            var result = new List<PerkBonusDto>(bonuses?.Count ?? 0);
            if (bonuses == null)
            {
                return result;
            }

            for (int i = 0; i < bonuses.Count; i++)
            {
                var b = bonuses[i];
                result.Add(new PerkBonusDto
                {
                    Kind = (int)b.Kind,
                    TargetId = b.TargetId,
                    Delta = b.Delta
                });
            }

            return result;
        }

        private static HeroPlanState CreateCorruptedState(string rawJson)
        {
            return new HeroPlanState
            {
                Revision = 0,
                Plan = null,
                History = new List<PlanHistoryEntry>(),
                IsCorrupted = true,
                RawCorruptedJson = rawJson ?? string.Empty
            };
        }

        private static string SerializeObject<T>(T instance)
        {
            var serializer = new DataContractJsonSerializer(typeof(T), SerializerSettings);
            using (var ms = new MemoryStream())
            {
                serializer.WriteObject(ms, instance);
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        private static bool TryDeserializeObject<T>(string json, out T value) where T : class
        {
            value = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            string trimmed = json.Trim();
            if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[trimmed.Length - 1] != '}')
            {
                return false;
            }

            try
            {
                var serializer = new DataContractJsonSerializer(typeof(T), SerializerSettings);
                byte[] bytes = Utf8NoBom.GetBytes(trimmed);
                using (var ms = new MemoryStream(bytes))
                {
                    value = serializer.ReadObject(ms) as T;
                    return value != null;
                }
            }
            catch
            {
                value = null;
                return false;
            }
        }
    }
}
