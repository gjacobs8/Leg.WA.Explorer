using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WALeg.Desktop;

internal sealed class ReaderWindow : Window
{
    private const string Site = "https://www.naturalreaders.com/online/";
    private readonly TextBlock status = new() { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(8) };
    private readonly Button retry = new() { Content="Send and play", Margin=new Thickness(4) };
    private readonly WebView2 web = new();
    private readonly string passage;
    private bool closed;

    internal ReaderWindow(string text)
    {
        passage = text;
        Width=1050; Height=780; MinWidth=500; MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.Manual; // Let Windows position each new reader.
        var panel = new DockPanel();
        var bar = new WrapPanel();
        var copy = new Button { Content="Copy text", Margin=new Thickness(4) };
        var browser = new Button { Content="Copy and open in browser", Margin=new Thickness(4) };
        bar.Children.Add(retry);
        bar.Children.Add(copy);
        bar.Children.Add(browser);
        DockPanel.SetDock(bar,Dock.Top);
        DockPanel.SetDock(status,Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(status);
        panel.Children.Add(web);
        Content=panel;
        copy.Click += (_,_) => Copy(false);
        browser.Click += (_,_) => Copy(true);
        retry.Click += async (_,_) => await Send(false);
        Loaded += async (_,_) => await Send(true);
        Closed += (_,_) => { closed=true; web.Dispose(); };
    }

    private void Copy(bool launch)
    {
        try
        {
            Clipboard.SetText(passage);
            status.Text="Copied. Paste in Text to Speech with Ctrl+V and press Play.";
            if (launch) Process.Start(new ProcessStartInfo(Site) { UseShellExecute=true });
        }
        catch (Exception ex) { status.Text=ex.Message; }
    }

    private async Task Send(bool initialize)
    {
        retry.IsEnabled=false;
        status.Text="Opening NaturalReader. Complete any setup, then choose Send and play.";
        try
        {
            if (initialize || web.CoreWebView2 == null)
            {
                var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WALeg","NaturalReader");
                var env=await CoreWebView2Environment.CreateAsync(null,folder);
                if (closed) return;
                await web.EnsureCoreWebView2Async(env);
                if (closed) return;
                web.Source=new Uri(Site);
            }
            string script=BuildScript(passage);
            for (int i=0; i<45 && !closed; i++)
            {
                await Task.Delay(350);
                if (closed) return;
                if (web.Source?.AbsoluteUri.StartsWith(Site,StringComparison.Ordinal)!=true) continue;
                string result=await web.ExecuteScriptAsync(script);
                if (closed) return;
                if (result is "null" or "\"wait\"") continue;
                status.Text=JsonSerializer.Deserialize<string>(result) ?? "Press Play in NaturalReader.";
                return;
            }
            if (!closed) status.Text="Open Text to Speech, finish setup and choose Send and play. You can also copy the text.";
        }
        catch (Exception ex)
        {
            if (!closed) status.Text="Use Copy and open in browser. Embedded reader unavailable. " + ex.Message;
        }
        finally { if (!closed) retry.IsEnabled=true; }
    }

    // Check the destination inside the same script as the insertion, even during redirects.
    internal static string BuildScript(string passage) => $$"""
        (() => {
          if (location.origin !== 'https://www.naturalreaders.com' || !location.pathname.startsWith('/online/')) return 'wait';
          const box = document.querySelector('#inputDiv[contenteditable="true"]');
          if (!box || !box.offsetWidth) return 'wait';
          const text = {{JsonSerializer.Serialize(passage)}};
          const clean = s => s.replace(/\s+/g,' ').trim();
          const old = clean(box.innerText);
          if (old !== clean(text)) {
            if (old && !(old.startsWith('Welcome to NaturalReader A.I. Text to Speech,') &&
                         old.endsWith('our most powerful features.')))
              return 'Existing text preserved. Clear the editor and choose Send and play.';
            box.focus();
            const range = document.createRange();
            range.selectNodeContents(box);
            const sel = window.getSelection();
            sel.removeAllRanges();
            sel.addRange(range);
            document.execCommand('insertText',false,text);
            if (clean(box.innerText) !== clean(text)) return 'Check the inserted text. Use Copy text and paste manually if needed.';
          }
          const play = document.querySelector('button[aria-label="read button [reading bar]"]');
          if (!play || play.disabled || !play.offsetWidth || play.getAttribute('pw-play') !== 'pause')
            return 'Text ready. Use the NaturalReader playback controls.';
          play.click();
          return 'Playback requested. If listening does not start, press Play in NaturalReader.';
        })()
        """;
}
