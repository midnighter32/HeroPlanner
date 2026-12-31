using Common.Messaging;
using ProtoBuf;

namespace HeroPlanner.Coop.Messages
{
    [ProtoContract]
    public class PlanResponse : IEvent
    {
        public PlanResponse()
        {
        }

        [ProtoMember(1)]
        public long RequestId { get; set; }

        [ProtoMember(2)]
        public string HeroId { get; set; }

        [ProtoMember(3)]
        public int Status { get; set; }

        [ProtoMember(4)]
        public string StateJson { get; set; }

        [ProtoMember(5)]
        public string QuoteId { get; set; }

        [ProtoMember(6)]
        public string QuoteJson { get; set; }
    }
}
