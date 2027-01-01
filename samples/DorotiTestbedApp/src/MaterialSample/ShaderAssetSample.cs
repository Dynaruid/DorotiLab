using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Ui;
using M = Doroti.Material;

namespace MaterialSample;

/// <summary>
/// Draws the program the build makes from assets/shaders/aurora.wgsl. It is loaded by
/// its registered key through <see cref="FragmentProgram.fromAsset(string)"/>, which is
/// what <c>AuroraShader.Load</c> calls, and drawn at a phase the button advances.
/// Start the app with DOROTI_SAMPLE=shader.
/// </summary>
public sealed class ShaderAssetSample : StatefulWidget
{
    public override IState createState() => new ShaderAssetState();
}

public sealed class ShaderAssetState : State<ShaderAssetSample>
{
    private const double PhaseStep = 0.8;
    private FragmentShader? _aurora;
    private string? _error;
    private int _step;

    public override void initState()
    {
        base.initState();
        _ = Load();
    }

    private async Task Load()
    {
        try
        {
            var program = await AuroraShader.Load();
            if (!mounted) return;
            setState(() => _aurora = program.fragmentShader());
        }
        catch (Exception error)
        {
            if (mounted) setState(() => _error = error.Message);
        }
    }

    public override void dispose()
    {
        _aurora?.dispose();
        _aurora = null;
        base.dispose();
    }

    public override Widget build(BuildContext context)
    {
        Widget panel = _aurora is { } aurora
            ? new ShaderMask(
                shaderCallback: bounds =>
                {
                    AuroraShader.SetUSize(aurora, bounds.width, bounds.height);
                    AuroraShader.SetUPhase(aurora, _step * PhaseStep);
                    return aurora;
                },
                child: new ColoredBox(color: new Color(0xffffffff)))
            : new Center(child: new Text(_error is null ? "Loading shader" : $"Shader unavailable: {_error}"));
        return new M.Scaffold(body: new Center(child: new Column(mainAxisSize: Doroti.Framework.Rendering.MainAxisSize.min, spacing: 16, children:
        [
            new Text($"{AuroraShader.AssetKey} at phase {_step * PhaseStep:0.0}"),
            new SizedBox(width: 360, height: 200, child: panel),
            new M.ElevatedButton(onPressed: () => setState(() => _step++), child: new Text("Advance phase")),
        ])));
    }
}
