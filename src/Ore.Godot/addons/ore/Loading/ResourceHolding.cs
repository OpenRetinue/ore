// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>
/// Holds what a game loads again and again in a <see cref="ResourcePreloader"/>, under its path, which lets go of all of it when it is
/// freed. Godot's C# binding can lose a resource that only a collected wrapper held, when Godot takes the resource from its cache again
/// before the finalizer of the wrapper has run, and then logs that a handle is not initialized (godotengine/godot issues 124587 and
/// 124498). A resource that a node holds as well does not depend on its wrapper.
/// </summary>
public static class ResourceHolding
{
    /// <summary>The resource at a path, loaded the first time and held from then on, or null if there is none or it is not a
    /// <typeparamref name="T"/>.</summary>
    public static T? Hold<T>(this ResourcePreloader holder, string path)
        where T : Resource
    {
        System.ArgumentNullException.ThrowIfNull(holder);
        if (holder.HasResource(path))
        {
            return holder.GetResource(path) as T;
        }
        if (!ResourceLoader.Exists(path) || ResourceLoader.Load(path) is not { } loaded)
        {
            return null;
        }
        holder.AddResource(path, loaded);
        return loaded as T;
    }
}
