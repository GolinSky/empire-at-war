namespace EmpireAtWar.Battle.Entities
{
    public sealed class MiniMapKindFacade : IMiniMapKindFacade
    {
        public MiniMapKindFacade(MiniMapKind kind) => Kind = kind;

        public MiniMapKind Kind { get; }
    }
}
