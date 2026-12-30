namespace FluentAllocation.ViewModels.Table
{
    // one item of the editor of a choice column: its text, a detail on its right (how full an option is), and whether
    // it can be picked; one that cannot is still listed
    public sealed record TableChoice(string Text, string Detail = "", bool IsEnabled = true)
    {
        public override string ToString() => Text;
    }
}
