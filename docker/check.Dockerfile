# Check image for Turbo Skimmer: tools and NuGet packages only, no project source, no secrets.
#
# Agent Manager runs `bash scripts/ci/check.sh` in this image: as user 1000, in /work,
# on a fresh copy of the source, WITHOUT network. So this image pre-loads every package the build needs:
#   - the test packages from Directory.Packages.props (and all their dependencies),
#   - the WindowsDesktop targeting pack (WPF, WinForms) and the Windows SDK projection pack,
#     which a Linux build of a net10.0-windows project downloads at restore time.
# The packages come from restoring and building throwaway projects with the same target frameworks,
# properties and package versions as the real ones. The throwaway projects are deleted afterwards.
#
# Keep in step with the repository:
#   - the SDK tag matches the SDK on the PC (global.json rolls forward from 10.0.100),
#   - TB_CORE_TFM / TB_WINDOWS_TFM match Directory.Build.props,
#   - the package versions match Directory.Packages.props.
# Build locally: bash scripts/ci/check-in-docker.sh
FROM mcr.microsoft.com/dotnet/sdk:10.0.203

ARG TB_CORE_TFM=net10.0
ARG TB_WINDOWS_TFM=net10.0-windows10.0.19041.0
ARG TEST_SDK_VERSION=18.12.0
ARG XUNIT_VERSION=2.9.3
ARG XUNIT_RUNNER_VERSION=4.0.1

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1 \
    DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK=1 \
    DOTNET_GENERATE_ASPNET_CERTIFICATE=false \
    NUGET_PACKAGES=/opt/nuget/packages

SHELL ["/bin/bash", "-o", "pipefail", "-c"]

RUN set -euxo pipefail; \
    warm=/tmp/warmup; \
    mkdir -p "$warm/core" "$warm/app" "$warm/core-tests" "$warm/windows-tests" "$NUGET_PACKAGES"; \
    cd "$warm"; \
    printf '%s\n' \
        '<Project><PropertyGroup>' \
        '  <LangVersion>14</LangVersion><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings>' \
        '  <TreatWarningsAsErrors>true</TreatWarningsAsErrors><AnalysisLevel>10.0</AnalysisLevel>' \
        '  <NuGetAudit>false</NuGetAudit><Deterministic>true</Deterministic>' \
        '</PropertyGroup></Project>' > Directory.Build.props; \
    printf '%s\n' \
        '<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup>' \
        "  <PackageVersion Include=\"Microsoft.NET.Test.Sdk\" Version=\"[${TEST_SDK_VERSION}]\" />" \
        "  <PackageVersion Include=\"xunit\" Version=\"[${XUNIT_VERSION}]\" />" \
        "  <PackageVersion Include=\"xunit.runner.visualstudio\" Version=\"[${XUNIT_RUNNER_VERSION}]\" />" \
        '</ItemGroup></Project>' > Directory.Packages.props; \
    printf '%s\n' \
        '<configuration><packageSources><clear />' \
        '  <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />' \
        '</packageSources></configuration>' > nuget.config; \
    printf '%s\n' \
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>${TB_CORE_TFM}</TargetFramework></PropertyGroup></Project>" \
        > core/core.csproj; \
    echo 'namespace Warm; public static class C { public static int One => 1; }' > core/C.cs; \
    printf '%s\n' \
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType>' \
        "  <TargetFramework>${TB_WINDOWS_TFM}</TargetFramework>" \
        '  <UseWPF>true</UseWPF><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting>' \
        '</PropertyGroup><ItemGroup><Using Remove="System.Windows.Forms" /><Using Remove="System.Drawing" /></ItemGroup>' \
        '<ItemGroup><ProjectReference Include="../core/core.csproj" /></ItemGroup></Project>' > app/app.csproj; \
    printf '%s\n' \
        '<Application x:Class="Warm.App" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"' \
        '             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ShutdownMode="OnExplicitShutdown" />' > app/App.xaml; \
    echo 'namespace Warm; public sealed partial class App : System.Windows.Application { }' > app/App.xaml.cs; \
    for kind in core windows; do \
        if [ "$kind" = core ]; then tfm="$TB_CORE_TFM"; ref='../core/core.csproj'; extra=''; \
        else tfm="$TB_WINDOWS_TFM"; ref='../app/app.csproj'; \
             extra='<UseWPF>true</UseWPF><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting>'; fi; \
        printf '%s\n' \
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>${tfm}</TargetFramework>${extra}" \
            '  <IsPackable>false</IsPackable><IsTestProject>true</IsTestProject></PropertyGroup>' \
            '<ItemGroup><Using Remove="System.Windows.Forms" /><Using Remove="System.Drawing" /><Using Include="Xunit" /></ItemGroup>' \
            '<ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /><PackageReference Include="xunit" />' \
            '  <PackageReference Include="xunit.runner.visualstudio" PrivateAssets="all" /></ItemGroup>' \
            "<ItemGroup><ProjectReference Include=\"${ref}\" /></ItemGroup></Project>" > "$kind-tests/$kind-tests.csproj"; \
        echo 'namespace Warm; public sealed class T { [Fact] public void One_Always_IsOne() => Assert.Equal(1, C.One); }' \
            > "$kind-tests/T.cs"; \
    done; \
    dotnet new sln -n warm --format sln; \
    dotnet sln warm.sln add core/core.csproj app/app.csproj core-tests/core-tests.csproj windows-tests/windows-tests.csproj; \
    dotnet restore warm.sln; \
    dotnet build warm.sln -c Release --no-restore --disable-build-servers; \
    dotnet test core-tests/core-tests.csproj -c Release --no-build; \
    cd /; \
    rm -rf "$warm" /root/.dotnet /root/.local/share/NuGet /root/.nuget /tmp/NuGetScratch* /tmp/MSBuildTemp*; \
    chmod -R a+rwX /opt/nuget; \
    ls "$NUGET_PACKAGES"
