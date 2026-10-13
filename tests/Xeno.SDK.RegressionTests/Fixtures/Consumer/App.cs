public sealed class App : XenoApp
{
    public override void OnStart() { Page<Home>(); Navigate<Home>(); }
}

public sealed class Home : XenoPage
{
    public override XenoComponent Body() => Column(Text("Built with Xeno.SDK"),
        Text("No repository imports or manual runtime references"));
}
