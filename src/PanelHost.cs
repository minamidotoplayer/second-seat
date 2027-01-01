using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// The installed controller hosts the same six pages as Setup. Home has no
// administrator privileges. Only an explicit save starts the installed helper.
partial class SetupForm
{
    readonly ControlCenter home;
    bool unified { get {return home!=null;} }
    bool watching;
    string version;

    Dictionary<string,object> ReadInstalled()
    {
        var raw=File.ReadAllBytes(Path.Combine(Files.Data,"seat.json"));
        version=PanelSave.Fingerprint(raw);
        return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(raw).TrimStart('\ufeff'));
    }

    void AttachHome()
    {
        Text=ControlCenter.Caption;
        cancel.Text=L10n.T("Back"); cancel.Click+=(s,e)=>ShowHome();
        go.Text=L10n.T("Save");
        home.StateChanged+=()=>{
            QueuePlacement();
            if(!homeTab.Chosen) UpdateEditor();
        };
        Shown+=(s,e)=>home.Connect();
        Resize+=(s,e)=>home.UpdateMeter();
        EventHandler changed=(s,e)=>{if(!saving && !inspecting)home.Unsaved=true;};
        foreach(var c in table.Controls.OfType<CheckBox>()) c.CheckedChanged+=changed;
        foreach(var c in new[]{monitor,sound,refresh,user}) c.SelectionChangeCommitted+=changed;
        password.TextChanged+=changed;
        mouse.TextChanged+=changed; keyboard.TextChanged+=changed;
        var count=apps.Items.Count;
        apps.SelectedIndexChanged+=(s,e)=>{if(count!=apps.Items.Count){count=apps.Items.Count;changed(s,e);}};
        ShowHome();
    }

    void WindowButtons(Control parent)
    {
        foreach(var button in new[]{minimizeWindow,closeWindow}){
            if(button.Parent==parent)continue;
            int x=button.Left+(parent==table ? home.Left : -home.Left);
            parent.Controls.Add(button);
            button.Left=x;
        }
    }

    void ShowHome()
    {
        if(!unified)return;
        WatchInput(false);
        if(wanted!=null){wanted.Text=L10n.T("Select Find"); wanted=null;}
        table.SuspendLayout();
        foreach(var item in sections) {
            item.Chosen=false; item.AccessibleDescription=null; item.Invalidate();
        }
        foreach(var group in pages) foreach(var c in group)c.Visible=false;
        homeTab.Chosen=true; homeTab.AccessibleDescription=L10n.T("Selected"); homeTab.Invalidate();
        pageTitle.Visible=go.Visible=cancel.Visible=said.Visible=false;
        AcceptButton=CancelButton=null;
        home.Visible=true;home.BringToFront();
        WindowButtons(home.Header);
        home.CancelAsk();
        table.ResumeLayout(true);
        ActiveControl=homeTab;
    }

    void ShowSettings(int index)
    {
        home.CancelAsk();
        WindowButtons(table);
        home.Visible=false;
        pageTitle.Visible=cancel.Visible=said.Visible=true;
        CancelButton=cancel;
        ActiveControl=sections[index];
        UpdateEditor();
    }

    void UpdateEditor()
    {
        inspecting=!home.Editable;
        if(inspecting && wanted!=null){wanted.Text=L10n.T("Select Find");wanted=null;}
        WatchInput(!inspecting && sections[InputTab].Chosen);
        foreach(Control c in table.Controls)
            if(c is SeatField || c is SeatSwitch)c.Enabled=!inspecting;
        AdjustInput(); UpdateUserServices(); UpdateList(); UpdatePreview();
        go.Visible=!inspecting && !Setup.Preview;
        AcceptButton=inspecting || Setup.Preview ? null : go;
        if(Setup.Preview) Say("Sample settings only.",false);
        else if(inspecting) Say("View only. Close seat 2 to edit.",false);
        else Say("Changes apply on the next open.",false);
    }
}
