# NuGetToCentral

A `dotnet` tool that moves package versions out of project files and into NuGet central package management.

## Install

```bash
dotnet tool install --global NuGetToCentral
```

## Usage

```bash
nuget-to-central <folder>
```

The tool finds every `.sln` and `.slnx` file under the folder. It skips `bin`, `obj`, `.git` and `node_modules`. For each solution it:

1. Reads the `PackageReference` items in each project and in each `Directory.Build.props` between the project and the folder.
2. Removes the `Version` from each reference.
3. Writes the versions to a `Directory.Packages.props` next to the solution, and turns on `ManagePackageVersionsCentrally` and `CentralPackageTransitivePinningEnabled`.

How versions are chosen:

- A plain version such as `13.0.1` is kept as written.
- A floating or open range such as `8.*` becomes the highest version on nuget.org that matches it.
- A version held in a property of the same project, such as `$(JsonVersion)`, uses that property's value.
- When projects ask for different versions of a package, the highest one wins.
- References under a conditional item group or `Choose` block get a matching conditional item group in `Directory.Packages.props`.
- An existing `Directory.Packages.props` is updated in place. Existing entries are changed rather than duplicated.

The tool leaves a reference as it is, and prints a warning, when it cannot read the version or no published version matches. References that already have no version are also left alone.

Nothing is written until every file has been read. A run that fails part way leaves the files unchanged.

The built-in rules group packages that share a version property, such as Splat, ReactiveUI, Avalonia and Fody, as the ReactiveUI repositories expect.

## Building

```bash
cd src
dotnet build NuGetToCentral.slnx
dotnet test --project tests/NuGetToCentral.Tests/NuGetToCentral.Tests.csproj
```

The tool and its tests load MSBuild from the installed .NET SDK, so the .NET 10 or .NET 11 SDK must be installed.

## License

MIT. See [LICENSE](LICENSE).
