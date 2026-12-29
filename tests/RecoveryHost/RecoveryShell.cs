namespace Trazo.Rehearsal;

internal static class RecoveryShell
{
    internal static bool IsPage(string path) =>
        path is "/" or "/index.html" or "/activities" or "/body" or "/progress" or "/progress/evolution" ||
        path.StartsWith("/activities/", StringComparison.Ordinal) && Guid.TryParseExact(path[12..], "D", out _);

    // Adapt the built Vite shell only in this process. No edits to the production bundle.
    internal static string Load(bool privateCopy)
    {
        string html = File.ReadAllText("frontend/dist/index.html");
        if (!html.Contains("<body>") || !html.Contains("</head>")) throw new InvalidDataException();
        return html.Replace("<title>", "<title>Ensayo local · ").Replace("</head>", Styles + "</head>")
            .Replace("<body>", $"""
                <body>
                <div id="recovery-notice" role="status">
                  <strong>Recuperación local</strong><span>Solo lectura</span><span>{(privateCopy ? "Copia privada" : "Datos sintéticos")}</span>
                </div>
                """);
    }

    private const string Styles = """
        <style>
        :root { --recovery-height: 36px; scroll-padding-top: var(--recovery-height); }
        #recovery-notice {
          height:var(--recovery-height); position:fixed; inset:0 0 auto; z-index:10000;
          background:#ffdc94; color:#302308; border-bottom:1px solid #bc8a35;
          display:flex; align-items:center; justify-content:center; gap:14px;
          font:500 13px/1.1 "DM Sans",sans-serif;
        }
        #recovery-notice span { border-left:1px solid #99733b; padding-left:14px }
        #recovery-notice strong { font-weight:800 }
        #root { padding-top:var(--recovery-height) }
        #root .login-page, #root .app-shell { min-height:calc(100dvh - var(--recovery-height)) }
        #root a[href="/activities/new"], #root a[href="/import"], #root .delete-area,
        #root .body-layout > section:has(form), #root .theme-trigger { display:none }
        #root .body-layout { grid-template-columns:1fr }
        @media(min-width:561px){ #root .sidebar { top:var(--recovery-height) } }
        @media(max-width:560px){
          #recovery-notice { font-size:clamp(10px,3vw,12px); gap:7px }
          #recovery-notice span { padding-left:7px }
          #root .sidebar nav a { flex:1; padding-inline:4px }
        }
        </style>
        """;
}
