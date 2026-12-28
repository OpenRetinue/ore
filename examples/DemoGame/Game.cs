// Copyright (C) 2026 ORE team and contributors
// SPDX-License-Identifier: 0BSD

using Godot;
using Ore.Content;
using Ore.Godot;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Definitions;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace DemoGame;

/// <summary>Shows the world, and turns clicks into orders of the hero.</summary>
public partial class Game : Node3D
{
    private readonly WorldHost _host = new();
    private readonly PlayerOrders _orders = new();
    private readonly Dictionary<EntityId, (MeshInstance3D Mesh, Label3D Label)> _shownPeople = [];
    private readonly HashSet<EntityId> _shownThings = [];
    private readonly List<EntityId> _found = [];
    private readonly List<PresentStatus> _statuses = [];
    private GameRules _rules = null!;
    private BodyPicker _bodies = null!;
    private Label _message = null!;

    public override void _Ready()
    {
        _message = GetNode<Label>("Message");
        _rules = new GameRules(new GodotContentFiles());
        World? world = _rules.Start("camp", Engine.PhysicsTicksPerSecond, out IReadOnlyList<ContentProblem> problems);
        if (world is null)
        {
            _message.Text = string.Join('\n', problems);
            GD.PushError(_message.Text);
            return;
        }

        AddChild(_host);
        _bodies = new BodyPicker(_host);
        _host.BodyGone += (who, _) => _shownPeople.Remove(who);
        _host.Stepped += ShowPeople;
        _host.Stepped += ShowThings;
        _host.Show(world, who => MakeBody(world.View, who));
        _orders.Begin(world);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click
            && _host.World is { } world
            && world.View.TryFind(new DefinitionId("hero"), out EntityId hero))
        {
            Refusal? refusal = GiveOrder(world.View, hero, click.Position);
            _message.Text = refusal?.Reason ?? "";
        }
    }

    private Refusal? GiveOrder(WorldView world, EntityId hero, Vector2 pointer)
    {
        Camera3D camera = GetViewport().GetCamera3D();
        if (_bodies.TryPick(camera, pointer, who => who != hero && world.Exists(who), out EntityId body))
        {
            if (world.FindParameters<Usable>(body) is not null)
            {
                return _orders.Give(_rules.Usables.UseOrder, hero, new UseThingOrder(body, GameRules.WalkSpeed)).Refusal;
            }
            if (_rules.IsEnemy(world, hero, body))
            {
                AbilityOrder attack = new(_rules.Abilities.Find(new DefinitionId("slash")), new AbilityTarget(body));
                return _orders.Give(_rules.Abilities.UseOrder, hero, attack).Refusal;
            }
        }
        return GroundPicker.TryPick(camera, pointer, ground: null, height: 0, out NavigationPlace place)
            ? _orders.Give(_rules.Orders.Walk, hero, new WalkOrder(place, GameRules.WalkSpeed)).Refusal
            : null;
    }

    private Node3D MakeBody(WorldView world, EntityId who)
    {
        world.TryGetBody(who, out CylinderShape shape);
        string kind = _rules.Entities.TryGet(world, who, out EntityDefinition? definition) ? definition.Id.ToString() : "";
        Color color = kind switch
        {
            "hero" => Colors.RoyalBlue,
            "companion" => Colors.SeaGreen,
            "wolf" => Colors.Firebrick,
            _ => Colors.Goldenrod,
        };
        MeshInstance3D mesh = MakeMesh(new CylinderMesh { TopRadius = shape.Radius, BottomRadius = shape.Radius, Height = shape.Height }, color, shape.Height / 2);
        Label3D label = new()
        {
            Position = new Vector3(0, shape.Height + 0.2f, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 48,
            OutlineSize = 16,
            PixelSize = 0.008f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
        _shownPeople[who] = (mesh, label);

        Node3D body = new();
        body.AddChild(mesh);
        body.AddChild(label);
        return body;
    }

    private void ShowPeople(World world)
    {
        foreach ((EntityId who, (MeshInstance3D mesh, Label3D label)) in _shownPeople)
        {
            label.Text = Describe(world.View, who);
            if (label.Visible && world.View.IsDead(who))
            {
                label.Visible = false;
                mesh.RotationDegrees = new Vector3(90, 0, 0);
                mesh.Position = new Vector3(0, ((CylinderMesh)mesh.Mesh).BottomRadius, 0);
            }
        }
    }

    private string Describe(WorldView world, EntityId who)
    {
        string text = world.TryGetName(who, out DefinitionId name) ? name.ToString() : "";
        if (world.Has(who, _rules.Life))
        {
            text += $"\n{world.Get(who, _rules.Life):0} / {world.GetMaximum(who, _rules.Life):0}";
        }
        GameStatuses.Find(world, who, _statuses);
        return _statuses.Count == 0 ? text : $"{text}\n{string.Join("\n", _statuses.Select(status => status.Definition.Id))}";
    }

    // Volumes and items on the ground have no body, so the host does not ask for their nodes.
    private void ShowThings(World world)
    {
        world.View.FindVolumes(default, 100, _found);
        foreach (EntityId volume in _found.Where(_shownThings.Add))
        {
            Volume space = world.View.GetVolume(volume);
            ShowThing(volume, MakeMesh(new BoxMesh { Size = space.Shape.Size.ToGodot() }, new Color(Colors.SkyBlue, 0.4f), 0));
        }
        world.View.FindItemsNear(default, 100, _found);
        foreach (EntityId item in _found.Where(_shownThings.Add))
        {
            ShowThing(item, MakeMesh(new SphereMesh { Radius = 0.15f, Height = 0.3f }, Colors.Gold, 0.15f));
        }
    }

    private void ShowThing(EntityId thing, MeshInstance3D mesh)
    {
        Node3D node = new();
        node.AddChild(mesh);
        AddChild(node);
        _host.ShowThing(thing, node);
    }

    private static MeshInstance3D MakeMesh(PrimitiveMesh mesh, Color color, float height)
    {
        mesh.Material = new StandardMaterial3D { AlbedoColor = color, Transparency = color.A < 1 ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled };
        return new MeshInstance3D { Mesh = mesh, Position = new Vector3(0, height, 0) };
    }
}
