namespace EmpireAtWar.Ui.Base.Tooltip
{
    public interface ITooltipContentProvider
    {
        object Key { get; }
        object Source { get; }
        bool IsValid { get; }

        TooltipContent Build();
    }
}
