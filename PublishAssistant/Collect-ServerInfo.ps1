#Requires -Version 5.1
<#
.SYNOPSIS
Collects read-only IIS and filesystem facts needed to design a safe publish workflow.
.DESCRIPTION
Run in an elevated Windows PowerShell session on the target Windows Server.
No files are changed except the JSON report written to OutputPath.
This script never reads web.config contents, connection strings, or passwords.
.EXAMPLE
.\Collect-ServerInfo.ps1
.EXAMPLE
.\Collect-ServerInfo.ps1 -SiteName 'MySite' -ApplicationPath '/'
.EXAMPLE
.\Collect-ServerInfo.ps1 -SiteName 'Default Web Site' -TargetPhysicalPath 'E:\RayaWebApplication\WebShare\ES'
#>
[CmdletBinding()]
param(
    [string]$SiteName,
    [string]$ApplicationPath,
    [string]$TargetPhysicalPath,
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'

try {
    Import-Module WebAdministration -ErrorAction Stop
} catch {
    throw 'IIS WebAdministration module is unavailable. Run this on the IIS server with IIS Management Scripts and Tools installed.'
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

$sites = @(Get-Website | Sort-Object Name)
if ($sites.Count -eq 0) { throw 'No IIS websites were found.' }

function Normalize-PhysicalPath([string]$Path) {
    $expanded = [Environment]::ExpandEnvironmentVariables($Path.Trim())
    try { return [IO.Path]::GetFullPath($expanded).TrimEnd('\', '/') }
    catch { return $expanded.TrimEnd('\', '/') }
}

Write-Host 'IIS sites:'
$sites | Select-Object Name, Id, State, PhysicalPath | Format-Table -AutoSize | Out-Host

if ([string]::IsNullOrWhiteSpace($SiteName)) {
    $SiteName = Read-Host 'Enter the IIS site name that receives this ZIP'
}
$site = $sites | Where-Object { $_.Name -eq $SiteName } | Select-Object -First 1
if ($null -eq $site) { throw "IIS site '$SiteName' was not found." }

$apps = @(Get-WebApplication -Site $site.Name | Sort-Object Path)
Write-Host "Applications under '$($site.Name)':"
Write-Host '  /  (site root)'
$apps | Select-Object Path, PhysicalPath, ApplicationPool | Format-Table -AutoSize | Out-Host

if ([string]::IsNullOrWhiteSpace($ApplicationPath)) {
    if ([string]::IsNullOrWhiteSpace($TargetPhysicalPath)) {
        $ApplicationPath = Read-Host 'Enter /ApplicationName, a full physical path such as E:\Web\ES, or Enter for site root'
    }
}
if ($null -eq $ApplicationPath) { $ApplicationPath = '' } else { $ApplicationPath = $ApplicationPath.Trim() }
if ([string]::IsNullOrWhiteSpace($TargetPhysicalPath) -and $ApplicationPath -match '^(?:[A-Za-z]:[\\/]|\\\\)') {
    $TargetPhysicalPath = $ApplicationPath
    $ApplicationPath = ''
}

$selectionMode = 'IisApplication'
if (-not [string]::IsNullOrWhiteSpace($TargetPhysicalPath)) {
    $selectionMode = 'PhysicalPath'
    $fullPath = Normalize-PhysicalPath $TargetPhysicalPath
    $ApplicationPath = $null
} else {
    if ([string]::IsNullOrWhiteSpace($ApplicationPath)) { $ApplicationPath = '/' }
    if (-not $ApplicationPath.StartsWith('/')) { $ApplicationPath = '/' + $ApplicationPath }
    $ApplicationPath = $ApplicationPath.TrimEnd('/')
    if ($ApplicationPath.Length -eq 0) { $ApplicationPath = '/' }
    if ($ApplicationPath -eq '/') {
        $fullPath = Normalize-PhysicalPath ([string]$site.PhysicalPath)
    } else {
        $app = $apps | Where-Object { $_.Path -eq $ApplicationPath } | Select-Object -First 1
        if ($null -eq $app) { throw "Application '$ApplicationPath' was not found under site '$($site.Name)'." }
        $fullPath = Normalize-PhysicalPath ([string]$app.PhysicalPath)
    }
}

$pathExists = Test-Path -LiteralPath $fullPath -PathType Container
if ($pathExists) { $fullPath = (Resolve-Path -LiteralPath $fullPath).ProviderPath }

# Enumerate every IIS application, since many applications can share one physical directory.
$allMappings = @(
    foreach ($mappedSite in $sites) {
        [pscustomobject]@{
            SiteName = [string]$mappedSite.Name
            ApplicationPath = '/'
            PhysicalPath = Normalize-PhysicalPath ([string]$mappedSite.PhysicalPath)
            ApplicationPool = [string]$mappedSite.ApplicationPool
        }
        foreach ($mappedApp in @(Get-WebApplication -Site $mappedSite.Name)) {
            [pscustomobject]@{
                SiteName = [string]$mappedSite.Name
                ApplicationPath = [string]$mappedApp.Path
                PhysicalPath = Normalize-PhysicalPath ([string]$mappedApp.PhysicalPath)
                ApplicationPool = [string]$mappedApp.ApplicationPool
            }
        }
    }
)
$matchingMappings = @($allMappings | Where-Object { $_.PhysicalPath -eq $fullPath })
$poolNames = @($matchingMappings | Where-Object { -not [string]::IsNullOrWhiteSpace($_.ApplicationPool) } |
    Select-Object -ExpandProperty ApplicationPool -Unique)
$poolInfos = @(
    foreach ($poolName in $poolNames) {
        try {
            $pool = Get-Item -LiteralPath ("IIS:\AppPools\" + $poolName) -ErrorAction Stop
            [ordered]@{
                Name = $poolName
                State = [string](Get-WebAppPoolState -Name $poolName).Value
                ManagedRuntimeVersion = [string]$pool.ManagedRuntimeVersion
                ManagedPipelineMode = [string]$pool.ManagedPipelineMode
                Enable32BitAppOnWin64 = [bool]$pool.Enable32BitAppOnWin64
                IdentityType = [string]$pool.ProcessModel.IdentityType
                StartMode = [string]$pool.StartMode
            }
        } catch {
            [ordered]@{ Name = $poolName; Error = $_.Exception.Message }
        }
    }
)

$webConfigPath = [IO.Path]::Combine($fullPath, 'web.config')
$rootDirs = @()
$rootFiles = @()
$aclInfo = $null
if ($pathExists) {
    $rootDirs = @(Get-ChildItem -LiteralPath $fullPath -Force -Directory -ErrorAction Stop |
        Sort-Object Name | Select-Object -ExpandProperty Name)
    $rootFiles = @(Get-ChildItem -LiteralPath $fullPath -Force -File -ErrorAction Stop |
        Sort-Object Name | Select-Object -ExpandProperty Name)
    try {
        $acl = Get-Acl -LiteralPath $fullPath
        $aclInfo = [ordered]@{
            Owner = [string]$acl.Owner
            Access = @($acl.Access | Select-Object -First 30 | ForEach-Object {
                [ordered]@{
                    Identity = [string]$_.IdentityReference
                    Rights = [string]$_.FileSystemRights
                    Type = [string]$_.AccessControlType
                    Inherited = [bool]$_.IsInherited
                }
            })
        }
    } catch {
        $aclInfo = @{ Error = $_.Exception.Message }
    }
}

$diskInfo = $null
if ($fullPath -match '^[A-Za-z]:\\') {
    $driveName = $fullPath.Substring(0, 1)
    $drive = Get-PSDrive -Name $driveName -PSProvider FileSystem -ErrorAction SilentlyContinue
    if ($null -ne $drive) {
        $diskInfo = [ordered]@{
            Drive = $driveName + ':'
            FreeGB = [math]::Round($drive.Free / 1GB, 2)
            UsedGB = [math]::Round($drive.Used / 1GB, 2)
        }
    }
}

$inetStp = Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\InetStp' -ErrorAction SilentlyContinue
$netFramework = Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue
$os = Get-CimInstance Win32_OperatingSystem
$services = @('W3SVC', 'WAS') | ForEach-Object {
    $service = Get-Service -Name $_ -ErrorAction SilentlyContinue
    if ($null -ne $service) { [ordered]@{ Name = $service.Name; Status = [string]$service.Status } }
}

$features = @()
if (Get-Command Get-WindowsFeature -ErrorAction SilentlyContinue) {
    $features = @(Get-WindowsFeature -Name Web-Asp-Net45, Web-Net-Ext45, Web-ISAPI-Ext, Web-ISAPI-Filter, Web-Mgmt-Tools -ErrorAction SilentlyContinue |
        ForEach-Object { [ordered]@{ Name = $_.Name; Installed = [bool]$_.Installed } })
}

$report = [ordered]@{
    SchemaVersion = 2
    CollectedAt = (Get-Date).ToString('o')
    Computer = $env:COMPUTERNAME
    RunAs = $identity.Name
    IsAdministrator = $isAdmin
    OperatingSystem = [ordered]@{
        Caption = $os.Caption
        Version = $os.Version
        Architecture = $os.OSArchitecture
        PowerShellVersion = $PSVersionTable.PSVersion.ToString()
        NetFramework4Release = $netFramework.Release
    }
    IIS = [ordered]@{
        Version = if ($inetStp) { "$($inetStp.MajorVersion).$($inetStp.MinorVersion)" } else { $null }
        Services = @($services)
        Features = @($features)
        Sites = @($sites | ForEach-Object {
            [ordered]@{ Name = $_.Name; Id = $_.Id; State = [string]$_.State; PhysicalPath = [string]$_.PhysicalPath; ApplicationPool = [string]$_.ApplicationPool }
        })
    }
    Target = [ordered]@{
        SelectionMode = $selectionMode
        SiteName = $site.Name
        SiteState = [string]$site.State
        ApplicationPath = $ApplicationPath
        PhysicalPath = $fullPath
        PathExists = $pathExists
        SharedPathApplicationCount = $matchingMappings.Count
        ApplicationsUsingPhysicalPath = @($matchingMappings | ForEach-Object {
            [ordered]@{
                SiteName = $_.SiteName
                ApplicationPath = $_.ApplicationPath
                PhysicalPath = $_.PhysicalPath
                ApplicationPool = $_.ApplicationPool
            }
        })
        AppPoolsUsingPhysicalPath = @($poolInfos)
        Bindings = @(Get-WebBinding -Name $site.Name | ForEach-Object {
            [ordered]@{ Protocol = [string]$_.Protocol; BindingInformation = [string]$_.BindingInformation; SslFlags = [string]$_.SslFlags }
        })
        Applications = @($apps | ForEach-Object {
            [ordered]@{ Path = [string]$_.Path; PhysicalPath = [string]$_.PhysicalPath; ApplicationPool = [string]$_.ApplicationPool }
        })
        WebConfigExists = Test-Path -LiteralPath $webConfigPath -PathType Leaf
        AppOfflineExists = Test-Path -LiteralPath ([IO.Path]::Combine($fullPath, 'app_offline.htm')) -PathType Leaf
        BinExists = Test-Path -LiteralPath ([IO.Path]::Combine($fullPath, 'bin')) -PathType Container
        TopLevelDirectories = @($rootDirs)
        TopLevelFiles = @($rootFiles)
        FolderAcl = $aclInfo
        Disk = $diskInfo
    }
}

if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $desktop = [Environment]::GetFolderPath('Desktop')
    if ([string]::IsNullOrWhiteSpace($desktop) -or -not (Test-Path -LiteralPath $desktop)) { $desktop = $env:TEMP }
    $OutputPath = Join-Path $desktop ("PublishServerInfo-{0}-{1}.json" -f $env:COMPUTERNAME, (Get-Date -Format 'yyyyMMdd-HHmmss'))
}

$json = $report | ConvertTo-Json -Depth 8
$json | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host "Report saved: $OutputPath"
Write-Host 'The report contains paths and account names, but no configuration-file contents or passwords. Review it before sharing.'
