# Run in Windows PowerShell -STA. This only opens the sample preview off-screen.
param([string]$SaveTo)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot\..\SecondSeatPreview.exe"))
$assembly.GetType("Setup",$true).GetField("Preview").SetValue($null,$true)
$locale=$assembly.GetType('L10n',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$translate=$locale.GetMethod('T',$static)
function Get-PreviewString([string]$key) { $translate.Invoke($null,@($key)) }
function Get-SavedLanguage {
    $key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Second Seat')
    if ($key) {try { $key.GetValue('Language') } finally { $key.Dispose() }}
}
$savedLanguage=Get-SavedLanguage
if (!$locale.GetMethod('Select',$static).Invoke($null,@('en',$false))) {throw 'Cannot select English in memory'}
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
    $pages=Get-PreviewField 'sections'
    $picker=Get-PreviewField 'language'
    $menu=Get-PreviewField 'languages'
    if ($pages.Count -ne 6) {throw 'Expected six separate pages'}
    if ($form.Text -cne 'Second Seat  /  Preview' -or !$picker.Visible -or $picker.Text -cne 'English' -or $menu.Items.Count -ne 3) {
        throw 'Expected an English preview with three language choices'
    }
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

    # Exercise the actual language-change handler on the existing form and draft.
    $changeLanguage=$ty.GetMethod('ChangeLanguage',$flags)
    $refresh=Get-PreviewField 'refresh'
    $refresh.SelectedIndex=1
    $selectedRate=$refresh.SelectedItem
    $onlyApps=Get-PreviewField 'onlyApps'
    $onlyApps.Checked=$true
    foreach($code in 'ru','zh-CN','en') {
        [void]$changeLanguage.Invoke($form,@($code))
        [Windows.Forms.Application]::DoEvents()
        if ($locale.GetProperty('Code',$static).GetValue($null,$null) -cne $code -or (Get-SavedLanguage) -cne $savedLanguage) {
            throw "Language $code must apply only to this preview"
        }
        $checked=@($menu.Items | Where-Object Checked)
        if ($checked.Count -ne 1 -or $checked[0].Tag -cne $code -or $picker.Text -cne $checked[0].Text) {
            throw "Language picker out of sync for $code"
        }
        $scriptPattern=@{ru='[\u0400-\u04ff]';'zh-CN'='[\u4e00-\u9fff]';en='[A-Za-z]'}[$code]
        if ($form.Text -cne ('Second Seat  /  '+(Get-PreviewString 'Preview')) -or
            (Get-PreviewField 'go').Text -cne (Get-PreviewString 'Close preview') -or
            !$pages[4].Chosen -or !$master.Visible -or $title.Text -cne (Get-PreviewString 'User services') -or
            $title.Text -notmatch $scriptPattern -or (Get-PreviewField 'serviceCount').Text -notmatch $scriptPattern) {
            throw "Incomplete translation or selected page changed for $code"
        }
        if (!$master.Checked -or !$toggles[1].Checked -or !$toggles[2].Checked -or $toggles[0].Checked -or $toggles[3].Checked -or
            !$onlyApps.Checked -or ![object]::ReferenceEquals($selectedRate,$refresh.SelectedItem)) {throw "Draft changed for $code"}
        if ($code -eq 'en') {break}
        $suffix=$code.Split('-')[0]
        Save-Preview "panel-$suffix"
        $pages[0].PerformClick()
        if ($title.Text -cne (Get-PreviewString 'Windows account') -or $title.Text -notmatch $scriptPattern) {throw "Account page not translated for $code"}
        Save-Preview "page0-$suffix"
        if ($code -eq 'ru') {
            $pages[3].PerformClick()
            if ((Get-PreviewField 'addApp').Text -notmatch $scriptPattern) {throw 'Add app not translated'}
            Save-Preview 'page3-ru'
        }
        $pages[4].PerformClick()
    }
    $onlyApps.Checked=$false
    $refresh.SelectedIndex=0
    $master.Checked=$false
    $ty.GetMethod('SaveUserServices',$flags).Invoke($form,@($settings.PSObject.BaseObject))
    if($settings['pauseUserServices'] -or $settings['userServices'].Count -ne 2){throw 'Selection must persist while disabled'}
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
    'Preview passed. Six pages, EN/RU/zh-CN/EN, retained draft, opt-in, service mapping, disabled state, close.'
} finally {$form.Dispose()}
