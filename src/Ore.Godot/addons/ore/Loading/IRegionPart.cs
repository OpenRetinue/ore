// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Collections.Generic;
using System.Threading;
using Godot;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>Something that comes and goes with the scene of a region, such as its navigation ground or its solid ground, for
/// <see cref="RegionLoader"/>.</summary>
public interface IRegionPart
{
    /// <summary>The paths of the resources that <see cref="Prepare"/> and <see cref="PrepareScene"/> need beside the scene. They are loaded before both, so that <see cref="ResourceLoader.Load(string, string, ResourceLoader.CacheMode)"/>
    /// has them at once there, and are held until the region has joined or is given up. If one cannot be loaded, neither can the region. It is asked on the worker
    /// when the region is asked for, and what it gives is gone through there too, so it reads only what does not change meanwhile and touches no node. It is not asked for a region that
    /// <see cref="RegionLoader.Begin"/> makes at once, whose parts are prepared on the main thread. By default there are none.</summary>
    /// <remarks>Load nothing here. Any other load in <see cref="Prepare"/> or <see cref="PrepareScene"/> can wait for the main thread while that waits for the worker. A <c>new</c> of a C# class of the game that is a node or a resource loads its
    /// script too if nothing holds that. This waits for nobody but takes a millisecond or more, so the path of the script, such as <c>res://Door.cs</c>, may be named here as well.</remarks>
    IEnumerable<string> FindResources(string region) => [];

    /// <summary>Makes on the worker what <see cref="Attach"/> adds. It reads only what does not change meanwhile, such as the
    /// packed scene, which may be disposed after the call, and stops with an <see cref="System.OperationCanceledException"/> when its
    /// token says so.</summary>
    object? Prepare(string region, PackedScene scene, CancellationToken cancellationToken);

    /// <summary>Works on the scene of the region before it joins, such as to look up nodes and set values for each mesh. It is called once, after every part has prepared itself, in the order of the parts and
    /// on the same thread as <see cref="Prepare"/>. If it throws, the region cannot be loaded, and the scene is freed after <see cref="Discard"/>. By default there is nothing to do.</summary>
    /// <remarks>The scene is not in the tree yet: its nodes have no global transforms, and neither <see cref="Node._EnterTree"/> nor <see cref="Node._Ready"/> has run. They may be changed, and
    /// <paramref name="prepared"/> may keep them for <see cref="Attach"/>. Touch no other node. Do not change a resource that the scene uses, such as a mesh or a material: unless it is
    /// <see cref="Resource.ResourceLocalToScene"/>, regions that are already there may share it. Set the value on the node, or give the node a copy. Avoid making textures and
    /// changing or reading image data, which can wait for the rendering server.</remarks>
    /// <param name="region">The region.</param>
    /// <param name="scene">The root of its scene, which the loader frees.</param>
    /// <param name="prepared">What <see cref="Prepare"/> of this part returned.</param>
    /// <param name="cancellationToken">Says when the region is not wanted any more. Stop with an <see cref="System.OperationCanceledException"/> then.</param>
    void PrepareScene(string region, Node scene, object? prepared, CancellationToken cancellationToken)
    {
    }

    /// <summary>Adds a little of what was prepared ahead of <see cref="Attach"/>, for a part that is too much for one frame. It is called once a frame, between steps and
    /// inside <see cref="World.ChangeGround"/>, until every part has said that it is done, and <see cref="Attach"/> follows. The region is not there yet, so nobody may
    /// notice any of it. By default there is nothing to do ahead.</summary>
    /// <returns>Whether nothing is left to do ahead.</returns>
    bool AttachAhead(World world, string region, object? prepared) => true;

    /// <summary>Adds what was prepared, between steps, inside <see cref="World.ChangeGround"/>.</summary>
    void Attach(World world, string region, object? prepared);

    /// <summary>Takes away what <see cref="Attach"/> added, while the scene is still in the tree. The scene is hidden after it, but the scripts and bodies of a large one
    /// go on for some frames, see <see cref="SubtreeFreeing.Add"/>. It is also called when <see cref="Attach"/> threw, and then takes
    /// away as much as was added, before <see cref="Discard"/>. The same holds when the region is given up after <see cref="AttachAhead"/>, whose scene has not joined the
    /// tree then. The world may have stopped, see <see cref="World.HasFaulted"/>, and refuses every request then, but another world may share what the part added.</summary>
    void Detach(World world, string region);

    /// <summary>Frees what was prepared and is not attached, on the main thread.</summary>
    void Discard(object? prepared);
}
