using AdamAndEve.Core;
using Godot;

namespace AdamAndEve.Godot;

/// <summary>Who a <see cref="ProceduralHead3D"/> should be.</summary>
public enum HeadPerson
{
    Adam,
    Eve,
    Seed,
}

/// <summary>
/// A head you can drop into a scene: pick Adam, Eve or a seed, choose an
/// expression, and the node builds itself when it enters the tree.
///
/// Generation takes a few seconds, most of it painting skin and hair
/// textures, so this is a loading-screen cost rather than something to
/// do when a door opens. <see cref="Regenerate"/> is explicit for the
/// same reason — the node doesn't rebuild itself every time an exported
/// property changes in the inspector, because a four-second freeze per
/// keystroke in the seed field would make the node unusable in the
/// editor. Expressions are the exception: those are blend shape weights
/// on a mesh that already exists, so they're free and they animate.
/// </summary>
[GlobalClass]
public partial class ProceduralHead3D : Node3D
{
    [Export]
    public HeadPerson Person { get; set; } = HeadPerson.Adam;

    /// <summary>Used when <see cref="Person"/> is <see cref="HeadPerson.Seed"/>.
    /// The same seed always gives the same person.</summary>
    [Export]
    public int Seed { get; set; } = 42;

    /// <summary>An expression to wear, such as "smile". Empty means
    /// neutral. <c>Expressions.names</c> in the core lists them.</summary>
    [Export]
    public string Expression { get; set; } = "";

    [Export(PropertyHint.Range, "0,1,0.01")]
    public float ExpressionWeight { get; set; } = 1f;

    [Export]
    public bool ShowHair { get; set; } = true;

    /// <summary>
    /// Rotate the head to face -Z, Godot's forward. Off by default
    /// because the core's +Z comes out of the face, which means an
    /// unrotated head looks straight at a camera placed in front of it.
    /// Turn it on when the head goes on a character that walks where it
    /// faces.
    /// </summary>
    [Export]
    public bool FaceGodotForward { get; set; }

    [Export]
    public bool GenerateOnReady { get; set; } = true;

    /// <summary>The mesh instance holding the head, once generated.</summary>
    public MeshInstance3D? Head { get; private set; }

    /// <summary>The model the mesh came from, kept so a game can read the
    /// parameters or export the same person it just showed.</summary>
    public HeadModel? Model { get; private set; }

    /// <summary>What the core says about this person, for a name plate or
    /// a debug label.</summary>
    public string Description { get; private set; } = "";

    private readonly Dictionary<string, float> _weights = new(StringComparer.OrdinalIgnoreCase);

    public override void _Ready()
    {
        if (GenerateOnReady && Head is null) Regenerate();
    }

    /// <summary>
    /// Build (or rebuild) the person the exported properties describe.
    /// Synchronous and slow; call it from a loading step, or generate the
    /// model on a background thread yourself and hand it to
    /// <see cref="Show"/>, since the core is pure but Godot resources
    /// aren't thread-safe.
    /// </summary>
    public void Regenerate()
    {
        var parameters = Person switch
        {
            HeadPerson.Eve => People.eve,
            HeadPerson.Seed => People.sample(Seed),
            _ => People.adam,
        };
        Description = People.describe(parameters);
        var title = Person switch
        {
            HeadPerson.Eve => "Eve",
            HeadPerson.Seed => $"Seed {Seed}",
            _ => "Adam",
        };
        Show(Generator.generate(title, parameters));
    }

    /// <summary>Show a model generated elsewhere. Must run on Godot's
    /// main thread.</summary>
    public void Show(HeadModel model)
    {
        Model = model;
        Head?.QueueFree();
        Head = HeadModelConverter.ToMeshInstance(model, new HeadModelConverter.Options
        {
            HiddenMeshPatterns = ShowHair ? Array.Empty<string>() : new[] { "hair" },
        });
        AddChild(Head);

        RotationDegrees = FaceGodotForward
            ? new Vector3(RotationDegrees.X, 180f, RotationDegrees.Z)
            : RotationDegrees;

        _weights.Clear();
        if (Expression.Length > 0) SetExpression(Expression, ExpressionWeight);
    }

    /// <summary>The expressions this head can make.</summary>
    public string[] ExpressionNames =>
        Model is null ? Array.Empty<string>() : HeadModelConverter.BlendShapeNames(Model);

    /// <summary>
    /// Drive one blend shape. Weights are independent, so a smile and a
    /// blink combine the way the core authored them, and values outside
    /// 0..1 are allowed because over-driving a shape is a legitimate
    /// cartoon.
    /// </summary>
    public void SetExpression(string name, float weight)
    {
        if (Head is null) return;
        var index = Head.FindBlendShapeByName(new StringName(name));
        if (index < 0)
        {
            GD.PushWarning(
                $"ProceduralHead3D: no expression '{name}'. " +
                $"This head has: {string.Join(", ", ExpressionNames)}");
            return;
        }
        Head.SetBlendShapeValue(index, weight);
        _weights[name] = weight;
    }

    public float GetExpression(string name) =>
        _weights.TryGetValue(name, out var weight) ? weight : 0f;

    /// <summary>Back to neutral, every shape at zero.</summary>
    public void ClearExpressions()
    {
        if (Head?.Mesh is null) return;
        for (var i = 0; i < Head.Mesh.GetBlendShapeCount(); i++)
            Head.SetBlendShapeValue(i, 0f);
        _weights.Clear();
    }

    /// <summary>
    /// A blink, as a tween. This is here because it's the first thing
    /// anyone animates on a head and it's a good demonstration that the
    /// shapes work: the eyelids carry "blink", the head doesn't, and one
    /// weight still drives the lot.
    /// </summary>
    public void Blink(float seconds = 0.22f)
    {
        if (Head is null) return;
        var tween = CreateTween();
        tween.TweenMethod(Callable.From<float>(w => SetExpression("blink", w)),
            0f, 1f, seconds * 0.4f);
        tween.TweenMethod(Callable.From<float>(w => SetExpression("blink", w)),
            1f, 0f, seconds * 0.6f);
    }
}
