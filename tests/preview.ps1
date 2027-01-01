# Run in Windows PowerShell -STA. This only opens the sample preview off-screen.
param([string]$SaveTo)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot\..\SeatLabPreview.exe"))
$assembly.GetType("Setup",$true).GetField("Preview").SetValue($null,$true)
$ty=$assembly.GetType("SetupForm",$true)
$form=[Activator]::CreateInstance($ty)
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
function Get-PreviewField([string]$key) { $ty.GetField($key,$flags).GetValue($form) }
function Save-Preview([string]$name) {
    if(!$SaveTo){return}
    $picture=New-Object Drawing.Bitmap($form.Width,$form.Height)
    try{
        $form.DrawToBitmap($picture,[Drawing.Rectangle]::new(0,0,$form.Width,$form.Height))
        $picture.Save((Join-Path $SaveTo "$name.png"),[Drawing.Imaging.ImageFormat]::Png)
    }finally{$picture.Dispose()}
}
try {
    $form.StartPosition='Manual'
    $form.Location=New-Object Drawing.Point(-23000,-23000)
    $form.ShowInTaskbar=$false
    Add-Type -Namespace LabTest -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window,int how);'
    [void]$form.Handle
    if($form.Left -gt -20000){throw 'Expected off-screen test window'}
    [void][LabTest.Native]::ShowWindow($form.Handle,4)
    $form.CreateControl()
    [Windows.Forms.Application]::DoEvents()
    $title=Get-PreviewField 'pageTitle'
    $toggles=Get-PreviewField 'serviceOptions'
    $master=Get-PreviewField 'pauseUsers'
    if($title.Text -ne 'User services' -or $master.Checked -or $toggles.Count -ne 4 -or @($toggles | Where-Object Enabled).Count){throw 'Expected four opt-in controls'}
    Save-Preview 'services-default'
    $master.Checked=$true
    if(@($toggles | Where-Object Enabled).Count -ne 4){throw 'Missing service choices'}
    $toggles[1].Checked=$true
    $toggles[2].Checked=$true
    if((Get-PreviewField 'serviceCount').Text -ne '2 OF 4 SELECTED'){throw 'Count mismatch'}
    $settings=[System.Collections.Generic.Dictionary[string,object]]::new()
    $ty.GetMethod('SaveUserServices',$flags).Invoke($form,@($settings.PSObject.BaseObject))
    if(!$settings['pauseUserServices'] -or ($settings['userServices'] -join ',') -ne 'BcastDVRUserService,CDPUserSvc'){throw 'Option mapping failed'}
    Save-Preview 'services'
    $master.Checked=$false
    $ty.GetMethod('SaveUserServices',$flags).Invoke($form,@($settings.PSObject.BaseObject))
    if($settings['pauseUserServices'] -or $settings['userServices'].Count -ne 2){throw 'Selection must persist while disabled'}
    $pages=Get-PreviewField 'sections'
    if ($pages.Count -ne 6) {throw 'Expected six separate pages'}
    foreach ($i in 0,1,2,3,5,4) {
        $pages[$i].PerformClick()
        [Windows.Forms.Application]::DoEvents()
        $expected=if($i -eq 0){'Windows account'}else{$pages[$i].Text}
        if ($title.Text -ne $expected -or $master.Visible -ne ($i -eq 4)){throw "Page $i not isolated"}
        foreach($key in 'user','password','monitor','sound','refresh','sharedInput','onlyApps','pauseUsers','autoService') {
            $page = @{user=0;password=0;monitor=1;sound=1;refresh=1;sharedInput=2;onlyApps=3;pauseUsers=4;autoService=5}[$key]
            if ((Get-PreviewField $key).Visible -ne ($page -eq $i)) {throw "Wrong page for $key"}
        }
        Save-Preview "page$i"
        if($i -eq 2){
            $main=Get-PreviewField 'sharedInput'
            $takeover=Get-PreviewField 'takeover'
            if(!$main.Checked -or $takeover.Enabled) {throw 'Expected main controls only'}
            $main.Checked=$false
            if(!$takeover.Enabled -or !$takeover.Checked){throw 'Expected optional takeover in dedicated mode'}
            Save-Preview 'takeover'
            $takeover.Checked=$false
            $main.Checked=$true
            $main.Checked=$false
            if($takeover.Checked){throw 'Takeover opt out lost'}
            $main.Checked=$true
        }
    }
    if ((Get-PreviewField 'password').Enabled -or (Get-PreviewField 'go').Text -ne 'Close preview') {throw 'Expected non-installing preview'}
    (Get-PreviewField 'go').PerformClick()
    if (!$form.IsDisposed){throw 'Preview must close without setup'}
    'Preview passed. Six pages, opt-in, service mapping, disabled state, close.'
} finally {$form.Dispose()}
