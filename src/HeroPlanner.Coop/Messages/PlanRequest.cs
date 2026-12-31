using Common.Messaging;
using ProtoBuf;

namespace HeroPlanner.Coop.Messages
{
    [ProtoContract]
    public class PlanRequest : ICommand
    {
        public PlanRequest()
        {
        }

        [ProtoMember(1)]
        public long RequestId { get; set; }

        [ProtoMember(2)]
        public string HeroId { get; set; }

        [ProtoMember(3)]
        public int Operation { get; set; }

        [ProtoMember(4)]
        public long ExpectedRevision { get; set; }

        [ProtoMember(5)]
        public string PlanJson { get; set; }

        [ProtoMember(6)]
        public string[] ResetSkillIds { get; set; }

        [ProtoMember(7)]
        public string QuoteId { get; set; }
    }
}
