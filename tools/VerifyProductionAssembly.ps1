param(
    [Parameter(Mandatory)][string]$File,
    [Parameter(Mandatory)][version]$ExpectedVersion
)
$ErrorActionPreference = 'Stop'
$stream = [IO.File]::OpenRead((Resolve-Path $File).Path)
$pe = $null
try {
    $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
    $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
    $version = $metadata.GetAssemblyDefinition().Version
    if ($version -ne $ExpectedVersion) { throw "File version $version, expected $ExpectedVersion." }
    foreach ($handle in $metadata.TypeDefinitions) {
        $type = $metadata.GetTypeDefinition($handle)
        $name = $metadata.GetString($type.Namespace) + '.' + $metadata.GetString($type.Name)
        if ($name -match 'DispatcherCheck|AssessmentCheck|VisualCheck|HostCheck|NightReview|RegressionCheck') { throw "Test code in the plugin file: $name" }
    }
    # N.I.N.A. supplies every library the plugin uses; a new one would be missing on the user's computer.
    $allowed = '^(NINA\.|System($|\.)|mscorlib$|netstandard$|Microsoft\.(CSharp|Win32)|Presentation(Core|Framework)|WindowsBase$|UIAutomation|Newtonsoft\.Json$|Nito\.AsyncEx)'
    foreach ($handle in $metadata.AssemblyReferences) {
        $name = $metadata.GetString($metadata.GetAssemblyReference($handle).Name)
        if ($name -notmatch $allowed) { throw "The plugin needs a library N.I.N.A. may not have: $name" }
    }
    Write-Output "QualitySessionMeter.dll $version verified."
} finally {
    if ($null -ne $pe) { $pe.Dispose() }
    $stream.Dispose()
}
