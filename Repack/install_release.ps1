param([ValidateSet('install','uninstall')][string]$Action, [switch]$NoLaunch)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

function Resolve-Contained([string]$Relative) {
    $path = $root
    foreach ($part in ($Relative -split '[/\\]')) {
        if (!$part -or $part -in '.', '..' -or $part -match '[:<>"|?*]') { throw '补丁中包含无效路径。' }
        $path = Join-Path $path $part
        if ((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw '补丁路径不能包含目录联接或符号链接。'
        }
    }
    return $path
}

function Get-Digest([string]$Path) {
    if ([IO.File]::Exists($Path)) {
        $stream = [IO.File]::OpenRead($Path)
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try { return ([BitConverter]::ToString($algorithm.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
        finally { $stream.Dispose(); $algorithm.Dispose() }
    }
}

$stage = $null
$lock = $null
try {
    $config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'config.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ((Get-Digest (Resolve-Contained $config.exe)) -ne $config.exe_sha256) {
        throw '请将补丁解压到受支持版本的游戏目录。'
    }
    if (@(Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($config.exe)) -ErrorAction SilentlyContinue).Count) {
        throw '请先退出游戏，再运行脚本。'
    }
    $state = Resolve-Contained '.zfy-localization'
    [IO.Directory]::CreateDirectory($state) | Out-Null
    $lock = [IO.File]::Open((Resolve-Contained '.zfy-localization/delta.lock'), 'OpenOrCreate', 'Write', 'None')
    $engine = Join-Path $PSScriptRoot 'patch.ps1'
    if ($Action -eq 'uninstall') {
        & $engine -Action uninstall -NoLaunch:$NoLaunch
        exit $LASTEXITCODE
    }

    $manifest = Get-Content -LiteralPath (Resolve-Contained 'PATCH_MANIFEST.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $result = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'result_hashes.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $byPath = @{}
    foreach ($entry in $result.files) {
        if ($byPath.ContainsKey($entry.path)) { throw '补丁清单包含重复路径。' }
        $byPath[$entry.path] = $entry
    }
    if ($manifest.files.Count -ne $byPath.Count -or !$byPath.Count) { throw '补丁清单与载荷不符。' }
    $checked = @{}
    foreach ($file in $manifest.files) {
        $entry = $byPath[$file.path]
        if (!$entry -or $checked.ContainsKey($file.path) -or $entry.payload_sha256 -ne $file.sha256 -or
            (Get-Digest (Resolve-Contained $file.archive_path)) -ne $file.sha256) {
            throw '补丁文件不完整，请重新解压。'
        }
        $checked[$file.path] = $true
    }
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

public static class StaglandsDelta
{
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public IntPtr Data; public UIntPtr Length; public int Editable; }
    [StructLayout(LayoutKind.Sequential)]
    struct Output { public IntPtr Data; public UIntPtr Length; }

    [DllImport("msdelta.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ApplyDeltaB(long flags, Input source, Input delta, out Output output);

    [DllImport("msdelta.dll")]
    static extern bool DeltaFree(IntPtr output);

    static Input Buffer(GCHandle handle, byte[] bytes)
    {
        return new Input { Data = handle.AddrOfPinnedObject(), Length = (UIntPtr)bytes.Length };
    }

    static void ApplyChunk(byte[] source, byte[] delta, Stream stream, int expectedLength)
    {
        GCHandle s = default(GCHandle), d = default(GCHandle);
        Output output = default(Output);
        try {
            s = GCHandle.Alloc(source, GCHandleType.Pinned);
            d = GCHandle.Alloc(delta, GCHandleType.Pinned);
            if (!ApplyDeltaB(0, Buffer(s, source), Buffer(d, delta), out output))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (output.Length.ToUInt64() != (ulong)expectedLength)
                throw new InvalidDataException("Invalid delta output length.");
            byte[] bytes = new byte[expectedLength];
            Marshal.Copy(output.Data, bytes, 0, bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        } finally {
            if (output.Data != IntPtr.Zero) DeltaFree(output.Data);
            if (s.IsAllocated) s.Free();
            if (d.IsAllocated) d.Free();
        }
    }

    public static void Apply(string sourcePath, string deltaPath, string outputPath, long expectedLength)
    {
        const int Limit = 8 * 1024 * 1024;
        using (BinaryReader source = new BinaryReader(File.OpenRead(sourcePath)))
        using (BinaryReader delta = new BinaryReader(File.OpenRead(deltaPath)))
        using (FileStream output = File.Create(outputPath)) {
            if (delta.ReadUInt32() != 0x31534d5a) throw new InvalidDataException("Invalid delta header.");
            while (delta.BaseStream.Position < delta.BaseStream.Length) {
                int oldLength = delta.ReadInt32(), newLength = delta.ReadInt32(), deltaLength = delta.ReadInt32();
                if (oldLength < 0 || oldLength > Limit || newLength < 0 || newLength > Limit ||
                    deltaLength < 0 || deltaLength > Limit * 2 || (newLength == 0) != (deltaLength == 0) ||
                    output.Length + newLength > expectedLength)
                    throw new InvalidDataException("Invalid delta chunk.");
                byte[] oldData = source.ReadBytes(oldLength), patch = delta.ReadBytes(deltaLength);
                if (oldData.Length != oldLength || patch.Length != deltaLength) throw new EndOfStreamException();
                if (newLength > 0) ApplyChunk(oldData, patch, output, newLength);
            }
            if (source.BaseStream.Position != source.BaseStream.Length || output.Length != expectedLength)
                throw new InvalidDataException("Invalid delta stream length.");
        }
    }
}
'@
    $stageRelative = '.zfy-localization/delta-' + [Guid]::NewGuid().ToString('N')
    $stage = Resolve-Contained $stageRelative
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    foreach ($file in $manifest.files) {
        $entry = $byPath[$file.path]
        $target = Resolve-Contained $file.path
        $current = Get-Digest $target
        if ($entry.original_sha256) {
            if ($current -eq $entry.target_sha256) {
                $file.archive_path = $file.path
            } else {
                $source = $target
                if ($current -ne $entry.original_sha256) {
                    $source = Resolve-Contained ('.zfy-localization/original/' + $file.path)
                }
                if ((Get-Digest $source) -ne $entry.original_sha256) {
                    throw "找不到与此补丁匹配的游戏原文件：$($file.path)"
                }
                $delta = Resolve-Contained $file.archive_path
                $file.archive_path = $stageRelative + '/' + $file.path
                $decoded = Resolve-Contained $file.archive_path
                [IO.Directory]::CreateDirectory((Split-Path -Parent $decoded)) | Out-Null
                [StaglandsDelta]::Apply($source, $delta, $decoded, $entry.size)
            }
        }
        if ((Get-Digest (Resolve-Contained $file.archive_path)) -ne $entry.target_sha256) {
            throw "汉化资源重建校验失败：$($file.path)"
        }
        $file.sha256 = $entry.target_sha256
        $file.size = $entry.size
    }
    $manifestRelative = $stageRelative + '/decoded.json'
    $manifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Resolve-Contained $manifestRelative) -Encoding UTF8
    & $engine -Action install -ManifestPath $manifestRelative -NoLaunch:$NoLaunch
    exit $LASTEXITCODE
} catch {
    Write-Host $_.Exception.Message
    exit 1
} finally {
    if ($stage -and $stage -eq (Resolve-Contained $stageRelative) -and [IO.Directory]::Exists($stage)) {
        [IO.Directory]::Delete($stage,$true)
    }
    if ($lock) { $lock.Dispose() }
}
