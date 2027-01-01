using System;
using System.Windows.Forms;

partial class SetupForm
{
    readonly Button language = new SeatButton("", "down", "rail");
    readonly ContextMenuStrip languages = new ContextMenuStrip();
    string notice;

    void AttachLanguage()
    {
        language.SetBounds(8,390,156,38);
        rail.Controls.Add(language);
        AddLanguage("en","English");
        AddLanguage("ru","Русский");
        AddLanguage("zh-CN","简体中文");
        language.Click+=(s,e)=>languages.Show(language,System.Drawing.Point.Empty,ToolStripDropDownDirection.AboveRight);
        Disposed+=(s,e)=>languages.Dispose();
        RefreshLanguageButton();
    }

    void AddLanguage(string code,string name)
    {
        var item=new ToolStripMenuItem(name) {Tag=code};
        item.Click+=(s,e)=>ChangeLanguage(code);
        languages.Items.Add(item);
    }

    void RefreshLanguageButton()
    {
        language.AccessibleName=L10n.T("Language");
        tip.SetToolTip(language,language.AccessibleName);
        foreach (ToolStripMenuItem item in languages.Items) {
            item.Checked=(string)item.Tag==L10n.Code;
            if(item.Checked) language.Text=item.Text;
        }
    }

    void ChangeLanguage(string code)
    {
        if(saving)return;
        bool saved=L10n.Select(code,!Setup.Preview);
        RefreshLanguageButton();
        TranslateDesign();
        var pending=unified && home.Unsaved;
        if(Setup.Preview) {
            if(!unified) Text="Second Seat  /  "+L10n.T("Preview");
            about.Text=L10n.T("Sign-in is available in the installer.");
            mouse.Text=keyboard.Text=L10n.T("Sample device");
        } else {
            Explain();
            if(mouseId==null) mouse.Text=L10n.T(wanted==mouse ? "Listening…" : "Select Find");
            if(keyboardId==null) keyboard.Text=L10n.T(wanted==keyboard ? "Listening…" : "Select Find");
        }
        if(unified) {
            home.Unsaved=pending;
            home.TranslateControl();
        }
        cancel.Text=L10n.T(unified ? "Back" : "Cancel");
        go.Text=L10n.T(unified ? "Save" : Setup.Preview ? "Close preview" : done ? "Done" : Setup.Installed ? "Save changes" : "Install");
        RefreshNotice();
        if(!saved) tip.Show(L10n.T("Only this window will use the selected language."),language,4000);
    }

    void RefreshNotice()
    {
        said.Text=L10n.Status(notice);
        tip.SetToolTip(said,said.Text);
    }
}
