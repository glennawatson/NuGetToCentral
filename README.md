# NuGetToCentral

A `dotnet` tool that moves the package versions in your projects into NuGet central package management. It runs on .NET 10 and .NET 11 on Linux, Windows and macOS.

The tool reads every solution under a folder, removes the `Version` from each `PackageReference`, and writes the versions to a `Directory.Packages.props` next to each solution. Your projects keep building against the same packages.

## Install

```sh
dotnet tool install --global NuGetToCentral
```

The tool loads MSBuild from your installed .NET SDK, so the .NET 10 or .NET 11 SDK must be installed.

## Convert a repository

```sh
nuget-to-central ./src
```

The tool finds every `.sln` and `.slnx` file under the folder and skips `bin`, `obj`, `.git` and `node_modules`. For each solution it:

1. Reads the `PackageReference` items in each project, and in each `Directory.Build.props` between the project and the folder you named.
2. Chooses one version for each package.
3. Removes the `Version` from each reference it converted.
4. Writes the versions to `Directory.Packages.props` beside the solution, and sets `ManagePackageVersionsCentrally` and `CentralPackageTransitivePinningEnabled`.

Nothing is written until every file has been read, so a run that fails or is cancelled with Ctrl+C leaves your files as they were. Commit or stash your work first, so you can review the change with `git diff`.

A project before conversion:

```xml
<ItemGroup>
  <PackageReference Include="Polly.Core" Version="8.*" />
  <PackageReference Include="Newtonsoft.Json" Version="13.0.1" />
</ItemGroup>
```

After conversion, the project keeps only the package names:

```xml
<ItemGroup>
  <PackageReference Include="Polly.Core" />
  <PackageReference Include="Newtonsoft.Json" />
</ItemGroup>
```

And `Directory.Packages.props` holds the versions:

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Newtonsoft.Json" Version="13.0.1" />
    <PackageVersion Include="Polly.Core" Version="8.9.1" />
  </ItemGroup>
</Project>
```

## How versions are chosen

- A version or range with an inclusive lower bound, such as `13.0.1` or `[8.0,9.0)`, becomes its lower bound. That is the version NuGet restores, so the tool does not contact nuget.org for it.
- A floating version such as `8.*` becomes the highest version on nuget.org that matches it. So does a range with an exclusive lower bound, such as `(1.0,)`.
- A version held in a property of the same file, such as `Version="$(JsonVersion)"`, uses the value of that property.
- When projects in one solution ask for different versions of a package, the highest version wins.

The tool leaves a reference unchanged, and prints a `warning:` line, when it cannot read the version or no published version matches. A reference that already has no version is treated as central already and is left alone.

## Conditions

References inside an `ItemGroup` with a `Condition`, or inside a `Choose`/`When` block, keep that condition. The tool writes a matching conditional `ItemGroup` in `Directory.Packages.props`.

```xml
<ItemGroup Condition="'$(OS)' == 'Windows_NT'">
  <PackageVersion Include="Microsoft.Windows.CsWin32" Version="0.3.106" />
</ItemGroup>
```

A conditional entry with the same version as the unconditional one is not written twice.

Some conditions only choose the kind of project, such as `$(IsTestProject)`. The tool treats those as unconditional. Unconditional references to `Microsoft.WindowsAppSDK` are placed under `'$(UseMaui)' != 'true'`.

## Shared version properties

Packages that are released together share one version property, so they move together. The tool writes the property with the highest version in use, and points each `PackageVersion` at it.

| Packages | Property |
|---|---|
| `Splat` and `Splat.*` | `SplatVersion` |
| `ReactiveUI` and `ReactiveUI.*` | `ReactiveUIVersion` |
| `Avalonia` and `Avalonia.*` | `AvaloniaVersion` |
| `Xamarin.Android.Support.*` | `XamarinAndroidSupportVersion` |
| `xunit` and `xunit.runner.console` | `XUnitVersion` |
| `Fody`, `FodyHelpers` and `FodyPackaging` | `FodyVersion` |
| `Microsoft.Maui.*` | `MauiVersion`, which the MAUI workload already declares |

```xml
<PropertyGroup>
  <SplatVersion>15.2.0</SplatVersion>
</PropertyGroup>
<ItemGroup>
  <PackageVersion Include="Splat" Version="$(SplatVersion)" />
  <PackageVersion Include="Splat.Drawing" Version="$(SplatVersion)" />
</ItemGroup>
```

## Run it again

You can run the tool on a repository that already uses central package management. Existing `PackageVersion` entries are updated in place and never duplicated. Entries for packages the projects no longer reference are kept, and existing properties keep their place in the file.

## Limits

- Only `Directory.Build.props` files inside the folder you name are changed. Files above it are left alone, so name the repository root to include a root `Directory.Build.props`.
- `Otherwise` blocks inside `Choose` are left as they are.
- A property used as a version must be declared in the same file as the reference.
- Floating versions are resolved against nuget.org only. Packages from other feeds need a plain version.

## Build and test

Use the .NET 11 SDK with the .NET 10 runtime to build and test both target frameworks.

```sh
cd src
dotnet build NuGetToCentral.slnx -c Release
dotnet test --project tests/NuGetToCentral.Tests/NuGetToCentral.Tests.csproj -c Release
```

The tests build real solutions in a temporary folder and use a fixed list of package versions, so they need no network.

To report a bug, request a feature or submit a pull request, see the [contributor guide](CONTRIBUTING.md).

## Licence

NuGetToCentral is [MIT licensed](https://github.com/glennawatson/NuGetToCentral/blob/master/LICENSE).

See [GitHub releases](https://github.com/glennawatson/NuGetToCentral/releases) for version notes, source commits and NuGet downloads.
