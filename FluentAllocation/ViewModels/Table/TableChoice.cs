namespace FluentAllocation.ViewModels.Table
{
    // one choice of the choice editor:
    // its text, a detail at its right (how full an option is) and whether it can be picked;
    // a choice that cannot be picked is still listed
    public sealed record TableChoice(string Text, string Detail = "", bool IsEnabled = true)
    {
        public override string ToString() => Text;
    }
}
