// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Definitions;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Tests.Ragdolls;

[TestClass]
public sealed class SkeletonDefinitionTests
{
    private const string Entities = """
        [
          { "id": "humanoid", "body": { "radius": 0.4, "height": 1.8 }, "death": { "kind": "ragdoll", "skeleton": "man" } },
          { "id": "guard", "inherits": "humanoid" }
        ]
        """;

    private const string Hips = """{ "name": "hips", "radiusMeters": 0.12, "lengthMeters": 0.2 }""";

    private const string Spine = """{ "name": "spine", "parent": "hips", "radiusMeters": 0.15, "lengthMeters": 0.3, "restPosition": [0, 0.25, 0] }""";

    [TestMethod]
    public void AKindOfCharacterFallsWithTheSkeletonOfTheKindThatItBuildsUpon()
    {
        (EntityDefinitions entities, string[] problems) = Load(Entities, $$"""[{ "id": "man", "massKilograms": 70, "bones": [{{Hips}}, {{Spine}}, { "name": "head", "parent": "spine", "radiusMeters": 0.1, "lengthMeters": 0.05, "restPosition": [0, 0.35, 0], "swingRadians": 0.6 }] }]""");

        Assert.IsEmpty(problems, string.Join('\n', problems));
        DeathBody death = entities.Find(new DefinitionId("guard"))!.Death!;
        Assert.AreEqual(DeathBodyKind.Ragdoll, death.Kind);
        RagdollSkeleton skeleton = death.Skeleton!.Definition.ToRagdoll();
        Assert.AreSequenceEqual([-1, 0, 1], skeleton.Bones.Select(static bone => bone.Parent).ToArray());
        Assert.AreEqual(70, skeleton.MassKilograms);
    }

    [TestMethod]
    [DataRow($$"""{{Hips}}, { "name": "spine", "parent": "neck", "radiusMeters": 0.1, "lengthMeters": 0.2 }""", "$[0].bones[1].parent", "'neck'")]
    [DataRow($$"""{{Hips}}, { "name": "spine", "radiusMeters": 0.1, "lengthMeters": 0.2 }""", "$[0].bones[1].parent", "first bone")]
    [DataRow($$"""{{Hips}}, {{Hips}}""", "$[0].bones[1].name", "'hips'")]
    [DataRow("""{ "name": "hips", "radiusMeters": 0, "lengthMeters": 0.2 }""", "$[0]", "capsule")]
    [DataRow($$"""{{Hips}}, { "name": "calf", "parent": "hips", "radiusMeters": 0.1, "lengthMeters": 0.2, "bendAxis": [1, 0, 0], "bendMostRadians": 2, "twistMostRadians": 0.1 }""", "$[0]", "limits of twist")]
    public void WhatIsWrongWithASkeletonIsReportedWithItsPlace(string bones, string path, string message)
    {
        string problem = Assert.ContainsSingle(Load(Entities, $$"""[{ "id": "man", "massKilograms": 70, "bones": [{{bones}}] }]""").Problems);

        Assert.Contains(path, problem);
        Assert.Contains(message, problem);
    }

    [TestMethod]
    public void ARagdollWithoutASkeletonIsAProblem()
    {
        string problem = Assert.ContainsSingle(Load("""[{ "id": "humanoid", "body": { "radius": 0.4, "height": 1.8 }, "death": { "kind": "ragdoll" } }]""", "[]").Problems);

        Assert.Contains("$[0].death.skeleton", problem);
    }

    [TestMethod]
    [DataRow("walk", "", "$[0].stands", "'walk'")]
    [DataRow("stand", "AAAA", "$[0].clips.short", "1 bones")]
    public void WhatIsWrongWithPosesIsReportedWithItsPlace(string stands, string other, string path, string message)
    {
        string stand = ClipPoses.ToText([new(default, System.Numerics.Quaternion.Identity)], 1);
        string clips = $"\"stand\": \"{stand}\"" + (other.Length > 0 ? $", \"short\": \"{other}\"" : "");

        string problem = Assert.ContainsSingle(Load(
            Entities,
            $$"""[{ "id": "man", "massKilograms": 70, "bones": [{{Hips}}] }]""",
            $$"""[{ "id": "man", "skeleton": "man", "stands": "{{stands}}", "clips": { {{clips}} } }]""").Problems);

        Assert.Contains(path, problem);
        Assert.Contains(message, problem);
    }

    private static (EntityDefinitions Entities, string[] Problems) Load(string entities, string skeletons, string poses = "[]")
    {
        GameSetup setup = new(new MemoryContentFiles { ["entities/a.json"] = entities, ["skeletons/a.json"] = skeletons, ["poses/a.json"] = poses });
        EntityDefinitions definitions = setup.AddEntities();
        setup.AddRagdolls();
        return (definitions, setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems)
            ? []
            : [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")]);
    }
}
