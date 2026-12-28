# Exporting a game from Godot

## Licences

The build puts the licence of ORE, those of the packages that it uses, and those of .NET beside the assemblies of the export, as `ORE-LICENSE.txt`, `ORE-THIRD-PARTY-NOTICES.txt`, `DOTNET-LICENSE.txt` and `DOTNET-THIRD-PARTY-NOTICES.txt`. That of Godot is for the game to show or to add: `Engine.GetLicenseText()`, and `Engine.GetCopyrightInfo()` with `Engine.GetLicenseInfo()` for the parts in it.

## Compiling ahead

`<PublishReadyToRun>true</PublishReadyToRun>` in the project file compiles most methods at the export. What is left are generic methods that ORE uses with types of another module. These lines compile ORE and the game as one unit:

```xml
<Target Name="CompileOreAhead" BeforeTargets="_CreateR2RImages">
  <ItemGroup>
    <_OreUnit Include="@(_ReadyToRunCompileList)" Condition="$([System.String]::Copy('%(Filename)').StartsWith('Ore.')) Or '%(Filename)' == '$(AssemblyName)'" />
  </ItemGroup>
  <Delete Files="@(_OreUnit->'%(OutputR2RImage)')" />
  <PropertyGroup>
    <PublishReadyToRunCrossgen2ExtraArgs>--inputbubble;@(_OreUnit->'--inputbubbleref:%(Identity)');--non-local-generics-module:*;--opt-cross-module:*</PublishReadyToRunCrossgen2ExtraArgs>
  </PropertyGroup>
</Target>
```

Export the whole game after each change of ORE. A module that was built alone and put into such an export can give wrong results without a word. The option is unsupported by .NET, so take the lines out if a later version refuses them.
