using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class CustomScriptsPersistenceTests
{
    private sealed class FakeIndicator : ICustomIndicator
    {
        public string Id => "VOLUME_SPIKE";
        public string DisplayName => "Volume spike";
        public string[] ComponentNames => new[] { "Spike" };
        public ComponentDisplayType[] DisplayTypes => new[] { ComponentDisplayType.Line };
        public Dictionary<string, double> DefaultParameters => new();
        public double[][] Calculate(ReadOnlySpan<Ohlcv> data, Dictionary<string, double> parameters)
            => new[] { new double[data.Length] };
    }

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>
        Open(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));

    [Fact]
    public async Task SavingACSharpScript_WritesItToSettings()
    {
        using var h = new BlazorTestHarness();
        var scripting = (IRoslynScriptingService)h.Ctx.Services.GetRequiredService(typeof(IRoslynScriptingService));
        scripting.CompileIndicatorAsync(Arg.Any<string>())
            .Returns(Task.FromResult(new CompileResult(true, new FakeIndicator(), Array.Empty<string>())));
        var cut = Open(h);
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-source").Input("public sealed class X : ICustomIndicator { }"));
        await cut.InvokeAsync(() => cut.Find("#cs-save").Click());

        cut.WaitForAssertion(() =>
            h.SettingsManager.Received().SetSetting("scripts.custom", Arg.Any<JToken>()));
        h.SettingsManager.Received().SaveSettings();
    }

    [Fact]
    public async Task ScriptsWrittenLastSession_AreListedOnOpen()
    {
        using var h = new BlazorTestHarness();
        h.SettingsManager.GetSetting("scripts.custom", Arg.Any<JToken?>()).Returns(
            JToken.FromObject(new List<CustomScript>
            {
                new("id-1", "Volume spike", "// code", false),
            }));

        var cut = Open(h);
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());

        cut.WaitForAssertion(() => Assert.Contains("Volume spike", cut.Markup));
    }

    [Fact]
    public void AnUnreadableScriptsSetting_OpensEmptyRatherThanThrowing()
    {
        using var h = new BlazorTestHarness();
        h.SettingsManager.GetSetting("scripts.custom", Arg.Any<JToken?>())
                         .Returns(JToken.FromObject("not a list"));

        var cut = Open(h);

        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
    }
}
