using Sandbox.UI;

/// <summary>
/// Full-featured GMod-inspired Expression 2 IDE window built with native s&box UI controls:
/// multi-tab editing, left file browser (FileSystem.Data e2/*.txt + Examples), Save/Save As,
/// search filter, line number gutter, live syntax/port validation, and safe focus teardown.
/// </summary>
public sealed class WireE2Tab
{
	public string Title;
	public string FileName; // relative to data/e2/ (without extension), null if unsaved/example
	public string Code;
	public bool Dirty;
}

public sealed class WireE2Editor
{
	private readonly List<WireE2Tab> tabs = new();
	private int activeIndex;
	private string filterText = "";

	private GameObject host;
	private Panel overlay;
	private Panel tabBar;
	private Panel fileList;
	private Panel gutter;
	private TextEntry codeEntry;
	private TextEntry filterEntry;
	private TextEntry saveNameEntry;
	private Label statusLabel;
	private Label statsLabel;
	private Label headerBadge;
	private Action<string> onCodeChanged;

	public bool IsOpen => host.IsValid();

	public static Dictionary<string, string> BuiltInExamples()
	{
		return new Dictionary<string, string>
		{
			["Hello Counter"] =
				"@name Hello E2\n" +
				"@inputs A B\n" +
				"@outputs Sum Count\n" +
				"@persist Count\n" +
				"if (first()) {\n" +
				"    interval(1000)\n" +
				"    Count = 0\n" +
				"}\n" +
				"if (clk()) {\n" +
				"    Count++\n" +
				"}\n" +
				"Sum = A + B\n",
			["Holo Orbit"] =
				"@name Holo Orbit\n" +
				"@persist T\n" +
				"if (first()) {\n" +
				"    runOnTick(1)\n" +
				"    holoCreate(1, entity():pos() + vec(0,0,25), vec(0.6,0.6,0.6), ang(0,0,0), vec(0,220,255), \"sphere\")\n" +
				"    holoCreate(2, entity():pos() + vec(20,0,25), vec(0.3,0.3,0.3), ang(0,0,0), vec(255,160,0), \"cube\")\n" +
				"}\n" +
				"T += 4\n" +
				"holoPos(1, entity():pos() + vec(0, 0, 25 + sin(T) * 5))\n" +
				"holoPos(2, entity():pos() + vec(cos(T) * 24, sin(T) * 24, 25))\n" +
				"holoAng(2, ang(0, T, 0))\n",
			["Ranger Radar"] =
				"@name Ranger Radar\n" +
				"@outputs Dist Hit Target:entity\n" +
				"if (first()) { interval(100) }\n" +
				"R = ranger(500)\n" +
				"Hit = R:hit()\n" +
				"Dist = round(R:distance(), 1)\n" +
				"Target = R:entity()\n",
			["Owner Tracker"] =
				"@name Owner Tracker\n" +
				"@outputs Dist Bearing AimPos:vector\n" +
				"if (first()) { interval(100) }\n" +
				"O = owner()\n" +
				"if (O:isValid()) {\n" +
				"    Dist = round(entity():pos():distance(O:pos()), 1)\n" +
				"    Bearing = round(entity():bearing(O:pos()), 1)\n" +
				"    AimPos = O:aimPos()\n" +
				"}\n",
			["Wirelink Screen"] =
				"@name Wirelink Screen\n" +
				"@inputs Screen:wirelink Value\n" +
				"@persist Tick\n" +
				"if (first()) { interval(250) }\n" +
				"Tick++\n" +
				"if (Screen:isValid()) {\n" +
				"    Screen[\"Label\", string] = \"E2 Tick #\" + Tick\n" +
				"    Screen[\"Text\", string] = \"Val: \" + round(Value, 2)\n" +
				"}\n",
			["Smooth Follow"] =
				"@name Smooth Follow\n" +
				"@persist Pos:vector\n" +
				"if (first()) {\n" +
				"    runOnTick(1)\n" +
				"    Pos = entity():pos() + vec(0, 0, 40)\n" +
				"    holoCreate(1, Pos, vec(0.5, 0.5, 0.5), ang(0,0,0), vec(120, 220, 255), \"sphere\")\n" +
				"}\n" +
				"O = owner()\n" +
				"if (O:isValid()) {\n" +
				"    Target = O:pos() + vec(0, 0, 85)\n" +
				"    Pos = mix(Pos, Target, 0.08)\n" +
				"    holoPos(1, Pos)\n" +
				"}\n",
		};
	}

	public string ActiveCode => tabs.Count > 0 && activeIndex >= 0 && activeIndex < tabs.Count ? tabs[activeIndex].Code : "";

	public void Open( string initialCode, string tabTitle, Action<string> onChanged )
	{
		onCodeChanged = onChanged;
		if ( tabs.Count == 0 )
		{
			tabs.Add( new WireE2Tab { Title = tabTitle ?? ExtractChipName( initialCode ), Code = initialCode ?? "" } );
			activeIndex = 0;
		}
		else if ( !string.IsNullOrEmpty( initialCode ) && initialCode != ActiveCode )
		{
			var existing = tabs.FindIndex( t => t.Code == initialCode );
			if ( existing >= 0 ) activeIndex = existing;
			else
			{
				tabs.Add( new WireE2Tab { Title = tabTitle ?? ExtractChipName( initialCode ), Code = initialCode } );
				activeIndex = tabs.Count - 1;
			}
		}

		if ( IsOpen )
		{
			RebuildTabs();
			SyncActiveTabToEditor();
			return;
		}

		FileSystem.Data.CreateDirectory( "e2" );

		host = new GameObject( true, "Wire E2 Editor" );
		host.NetworkMode = NetworkMode.Never;
		host.Flags |= GameObjectFlags.NotSaved;

		var screen = host.AddComponent<ScreenPanel>();
		screen.ZIndex = 1000;
		var root = screen.GetPanel();
		if ( !root.IsValid() ) { Close(); return; }

		overlay = root.AddChild<Panel>();
		overlay.Style.Set(
			"position: absolute; left: 0; top: 0; width: 100%; height: 100%; " +
			"background-color: rgba(0, 0, 0, 0.55); align-items: center; justify-content: center; " +
			"pointer-events: all;"
		);

		var window = overlay.AddChild<Panel>();
		window.Style.Set(
			"width: 1080px; height: 680px; max-width: 94%; max-height: 90%; flex-direction: column; " +
			"background-color: #161922; border: 1px solid rgba(255, 255, 255, 0.14); " +
			"border-radius: 8px; overflow: hidden; box-shadow: 0 16px 48px rgba(0, 0, 0, 0.65);"
		);

		BuildHeader( window );

		var mainSplit = window.AddChild<Panel>();
		mainSplit.Style.Set( "flex-direction: row; flex-grow: 1; min-height: 0; overflow: hidden;" );

		BuildSidebar( mainSplit );
		BuildWorkspace( mainSplit );
		BuildFooter( window );

		RebuildFileList();
		RebuildTabs();
		SyncActiveTabToEditor();
	}

	private void BuildHeader( Panel window )
	{
		var bar = window.AddChild<Panel>();
		bar.Style.Set(
			"height: 44px; padding: 0 12px; flex-direction: row; align-items: center; gap: 8px; flex-shrink: 0; " +
			"background-color: #1e2330; border-bottom: 1px solid rgba(255, 255, 255, 0.08);"
		);

		var title = bar.AddChild<Label>();
		title.Text = "Expression 2 Editor";
		title.Style.Set( "font-size: 14px; font-weight: 700; color: #ffffff;" );

		headerBadge = bar.AddChild<Label>();
		headerBadge.Style.Set(
			"font-size: 12px; font-weight: 600; color: #8ec5ff; " +
			"background-color: rgba(50, 115, 235, 0.18); padding: 2px 8px; border-radius: 4px;"
		);

		var spacer = bar.AddChild<Panel>();
		spacer.Style.Set( "flex-grow: 1;" );

		var newBtn = bar.AddChild<UIButton>();
		newBtn.Icon = "note_add";
		newBtn.Text = "New";
		newBtn.AddEventListener( "onclick", e => { NewTab(); e.StopPropagation(); } );

		var saveBtn = bar.AddChild<UIButton>();
		saveBtn.Icon = "save";
		saveBtn.Text = "Save";
		saveBtn.AddEventListener( "onclick", e => { SaveActiveTab(); e.StopPropagation(); } );

		var uploadBtn = bar.AddChild<UIButton>();
		uploadBtn.Icon = "check_circle";
		uploadBtn.Text = "Use & Close";
		uploadBtn.AddEventListener( "onclick", e => { CommitAndClose(); e.StopPropagation(); } );

		var closeBtn = bar.AddChild<UIButton>();
		closeBtn.Icon = "close";
		closeBtn.Text = "Close";
		closeBtn.AddEventListener( "onclick", e => { Close(); e.StopPropagation(); } );
	}

	private void BuildSidebar( Panel parent )
	{
		var side = parent.AddChild<Panel>();
		side.Style.Set(
			"width: 248px; flex-shrink: 0; flex-direction: column; " +
			"background-color: #13161f; border-right: 1px solid rgba(255, 255, 255, 0.08);"
		);

		// Search filter
		var searchRow = side.AddChild<Panel>();
		searchRow.Style.Set( "padding: 8px; border-bottom: 1px solid rgba(255, 255, 255, 0.06); flex-shrink: 0;" );
		filterEntry = searchRow.AddChild<TextEntry>();
		filterEntry.Placeholder = "Filter chips...";
		filterEntry.Style.Set(
			"width: 100%; height: 30px; padding: 0 8px; font-size: 12px; border-radius: 4px; " +
			"background-color: #1b202c; color: #e8eef7; border: 1px solid rgba(255, 255, 255, 0.12);"
		);
		filterEntry.AddEventListener( "onchange", _ =>
		{
			filterText = filterEntry.Text ?? "";
			RebuildFileList();
		} );

		// Scrollable files + examples list
		fileList = side.AddChild<Panel>();
		fileList.Style.Set( "flex-direction: column; flex-grow: 1; min-height: 0; overflow-y: scroll; padding: 6px;" );

		// Save As bar at bottom of sidebar
		var saveBar = side.AddChild<Panel>();
		saveBar.Style.Set(
			"padding: 8px; flex-direction: row; align-items: center; gap: 6px; flex-shrink: 0; " +
			"background-color: #181c27; border-top: 1px solid rgba(255, 255, 255, 0.08);"
		);
		saveNameEntry = saveBar.AddChild<TextEntry>();
		saveNameEntry.Placeholder = "filename";
		saveNameEntry.Style.Set(
			"flex-grow: 1; min-width: 0; height: 30px; padding: 0 8px; font-size: 12px; border-radius: 4px; " +
			"background-color: #10131a; color: #e8eef7; border: 1px solid rgba(255, 255, 255, 0.12);"
		);
		var saveAsBtn = saveBar.AddChild<UIButton>();
		saveAsBtn.Icon = "save";
		saveAsBtn.Tooltip = "Save to data/e2/";
		saveAsBtn.AddEventListener( "onclick", e => { SaveActiveTab(); e.StopPropagation(); } );
	}

	private void BuildWorkspace( Panel parent )
	{
		var work = parent.AddChild<Panel>();
		work.Style.Set( "flex-direction: column; flex-grow: 1; min-width: 0; min-height: 0;" );

		// Tab strip
		tabBar = work.AddChild<Panel>();
		tabBar.Style.Set(
			"height: 34px; flex-direction: row; align-items: stretch; flex-shrink: 0; " +
			"background-color: #141720; border-bottom: 1px solid rgba(255, 255, 255, 0.08); overflow: hidden;"
		);

		// Gutter + Code editor row
		var editRow = work.AddChild<Panel>();
		editRow.Style.Set( "flex-direction: row; flex-grow: 1; min-height: 0; background-color: #0e1117;" );

		gutter = editRow.AddChild<Panel>();
		gutter.Style.Set(
			"width: 44px; flex-shrink: 0; flex-direction: column; align-items: flex-end; " +
			"padding: 10px 8px 10px 4px; background-color: #12151e; " +
			"border-right: 1px solid rgba(255, 255, 255, 0.06); overflow: hidden;"
		);

		codeEntry = editRow.AddChild<TextEntry>();
		codeEntry.Multiline = true;
		codeEntry.Style.Set(
			"flex-grow: 1; min-width: 0; height: 100%; padding: 10px 12px; " +
			"background-color: #0e1117; color: #e8eef7; " +
			"font-family: Consolas; font-size: 13px; overflow-y: scroll;"
		);
		codeEntry.AddEventListener( "onchange", _ =>
		{
			if ( tabs.Count == 0 ) return;
			var tab = tabs[activeIndex];
			tab.Code = codeEntry.Text ?? "";
			tab.Dirty = true;
			tab.Title = ExtractChipName( tab.Code );
			onCodeChanged?.Invoke( tab.Code );
			RefreshValidationAndGutter();
			RebuildTabs();
		} );
	}

	private void BuildFooter( Panel window )
	{
		var footer = window.AddChild<Panel>();
		footer.Style.Set(
			"height: 36px; padding: 0 12px; flex-direction: row; align-items: center; gap: 10px; flex-shrink: 0; " +
			"background-color: #1e2330; border-top: 1px solid rgba(255, 255, 255, 0.08);"
		);

		statusLabel = footer.AddChild<Label>();
		statusLabel.Style.Set( "flex-grow: 1; font-size: 12px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis;" );

		statsLabel = footer.AddChild<Label>();
		statsLabel.Style.Set( "font-size: 11px; color: rgba(255, 255, 255, 0.55); flex-shrink: 0;" );
	}

	private void RebuildFileList()
	{
		if ( !fileList.IsValid() ) return;
		fileList.DeleteChildren( true );

		var needle = filterText?.Trim() ?? "";

		// Saved local chips
		AddSectionHeader( fileList, "Saved Chips (e2/)" );
		FileSystem.Data.CreateDirectory( "e2" );
		var savedFiles = FileSystem.Data.FindFile( "e2", "*.txt" ).OrderBy( f => f ).ToList();
		int shownSaved = 0;
		foreach ( var file in savedFiles )
		{
			var name = file.EndsWith( ".txt", StringComparison.OrdinalIgnoreCase ) ? file.Substring( 0, file.Length - 4 ) : file;
			if ( !string.IsNullOrEmpty( needle ) && !name.Contains( needle, StringComparison.OrdinalIgnoreCase ) ) continue;
			shownSaved++;
			var fileNameCopy = name;
			AddFileRow( fileList, name, canDelete: true,
				onOpen: () =>
				{
					var content = FileSystem.Data.ReadAllText( $"e2/{fileNameCopy}.txt" );
					OpenInTab( fileNameCopy, fileNameCopy, content );
				},
				onDelete: () =>
				{
					FileSystem.Data.DeleteFile( $"e2/{fileNameCopy}.txt" );
					RebuildFileList();
				} );
		}
		if ( shownSaved == 0 )
		{
			var empty = fileList.AddChild<Label>();
			empty.Text = string.IsNullOrEmpty( needle ) ? "No saved chips yet" : "No matches";
			empty.Style.Set( "font-size: 11px; color: rgba(255,255,255,0.4); padding: 4px 8px; margin-bottom: 6px;" );
		}

		// Built-in examples
		AddSectionHeader( fileList, "Examples" );
		foreach ( var kv in BuiltInExamples() )
		{
			if ( !string.IsNullOrEmpty( needle ) && !kv.Key.Contains( needle, StringComparison.OrdinalIgnoreCase ) ) continue;
			var exTitle = kv.Key;
			var exCode = kv.Value;
			AddFileRow( fileList, exTitle, canDelete: false,
				onOpen: () => OpenInTab( exTitle, null, exCode ),
				onDelete: null );
		}
	}

	private void AddSectionHeader( Panel parent, string text )
	{
		var lbl = parent.AddChild<Label>();
		lbl.Text = text.ToUpperInvariant();
		lbl.Style.Set(
			"font-size: 11px; font-weight: 700; color: rgba(255, 255, 255, 0.5); " +
			"padding: 8px 6px 4px 6px; letter-spacing: 0.5px;"
		);
	}

	private void AddFileRow( Panel parent, string label, bool canDelete, Action onOpen, Action onDelete )
	{
		var row = parent.AddChild<Panel>();
		row.Style.Set(
			"height: 28px; padding: 0 6px; border-radius: 4px; cursor: pointer; " +
			"flex-direction: row; align-items: center; gap: 6px; margin-bottom: 2px; " +
			"background-color: rgba(255, 255, 255, 0.04);"
		);
		var nameLbl = row.AddChild<Label>();
		nameLbl.Text = label;
		nameLbl.Style.Set(
			"flex-grow: 1; font-size: 12px; color: #dce4f2; " +
			"white-space: nowrap; overflow: hidden; text-overflow: ellipsis; pointer-events: none;"
		);
		row.AddEventListener( "onclick", e => { onOpen?.Invoke(); e.StopPropagation(); } );

		if ( canDelete && onDelete is not null )
		{
			var del = row.AddChild<Label>();
			del.Text = "×";
			del.Tooltip = "Delete file";
			del.Style.Set(
				"width: 18px; text-align: center; font-size: 14px; font-weight: 700; " +
				"color: rgba(255, 110, 110, 0.8); cursor: pointer;"
			);
			del.AddEventListener( "onclick", e => { onDelete(); e.StopPropagation(); } );
		}
	}

	private void RebuildTabs()
	{
		if ( !tabBar.IsValid() ) return;
		tabBar.DeleteChildren( true );

		for ( int i = 0; i < tabs.Count; i++ )
		{
			var idx = i;
			var tab = tabs[i];
			var isActive = idx == activeIndex;
			var item = tabBar.AddChild<Panel>();
			item.Style.Set(
				"height: 100%; padding: 0 10px; flex-direction: row; align-items: center; gap: 6px; " +
				"cursor: pointer; border-right: 1px solid rgba(255, 255, 255, 0.06); " +
				(isActive
					? "background-color: #0e1117; border-top: 2px solid #3273eb;"
					: "background-color: #181c27;")
			);

			var lbl = item.AddChild<Label>();
			lbl.Text = (tab.Dirty ? "* " : "") + (string.IsNullOrWhiteSpace( tab.Title ) ? "generic" : tab.Title);
			lbl.Style.Set(
				"font-size: 12px; font-weight: 600; pointer-events: none; " +
				(isActive ? "color: #ffffff;" : "color: rgba(255, 255, 255, 0.6);")
			);
			item.AddEventListener( "onclick", e =>
			{
				activeIndex = idx;
				SyncActiveTabToEditor();
				RebuildTabs();
				e.StopPropagation();
			} );

			if ( tabs.Count > 1 )
			{
				var x = item.AddChild<Label>();
				x.Text = "×";
				x.Style.Set( "font-size: 13px; color: rgba(255, 255, 255, 0.5); cursor: pointer; padding: 0 2px;" );
				x.AddEventListener( "onclick", e =>
				{
					tabs.RemoveAt( idx );
					activeIndex = Math.Clamp( activeIndex, 0, tabs.Count - 1 );
					SyncActiveTabToEditor();
					RebuildTabs();
					e.StopPropagation();
				} );
			}
		}

		var addBtn = tabBar.AddChild<Panel>();
		addBtn.Tooltip = "New Tab";
		addBtn.Style.Set(
			"width: 32px; height: 100%; align-items: center; justify-content: center; cursor: pointer;"
		);
		var plus = addBtn.AddChild<Label>();
		plus.Text = "+";
		plus.Style.Set( "font-size: 16px; font-weight: 700; color: rgba(255, 255, 255, 0.7); pointer-events: none;" );
		addBtn.AddEventListener( "onclick", e => { NewTab(); e.StopPropagation(); } );
	}

	private void OpenInTab( string title, string fileName, string code )
	{
		if ( !string.IsNullOrEmpty( fileName ) )
		{
			var existing = tabs.FindIndex( t => string.Equals( t.FileName, fileName, StringComparison.OrdinalIgnoreCase ) );
			if ( existing >= 0 )
			{
				activeIndex = existing;
				SyncActiveTabToEditor();
				RebuildTabs();
				return;
			}
		}
		tabs.Add( new WireE2Tab { Title = title, FileName = fileName, Code = code ?? "", Dirty = false } );
		activeIndex = tabs.Count - 1;
		SyncActiveTabToEditor();
		RebuildTabs();
	}

	private void NewTab()
	{
		var template = "@name new_chip\n@inputs \n@outputs \n@persist \n\nif (first()) {\n    \n}\n";
		tabs.Add( new WireE2Tab { Title = "new_chip", Code = template, Dirty = true } );
		activeIndex = tabs.Count - 1;
		SyncActiveTabToEditor();
		RebuildTabs();
	}

	private void SaveActiveTab()
	{
		if ( tabs.Count == 0 ) return;
		var tab = tabs[activeIndex];
		if ( codeEntry.IsValid() ) tab.Code = codeEntry.Text ?? "";

		var rawName = saveNameEntry.IsValid() && !string.IsNullOrWhiteSpace( saveNameEntry.Text )
			? saveNameEntry.Text.Trim()
			: (tab.FileName ?? ExtractChipName( tab.Code ));
		var safeName = SanitizeFileName( rawName );
		if ( string.IsNullOrEmpty( safeName ) ) safeName = "chip";

		FileSystem.Data.CreateDirectory( "e2" );
		FileSystem.Data.WriteAllText( $"e2/{safeName}.txt", tab.Code );
		tab.FileName = safeName;
		tab.Title = ExtractChipName( tab.Code );
		tab.Dirty = false;
		if ( saveNameEntry.IsValid() ) saveNameEntry.Text = safeName;
		onCodeChanged?.Invoke( tab.Code );
		RebuildFileList();
		RebuildTabs();
		RefreshValidationAndGutter();
		if ( statusLabel.IsValid() )
		{
			statusLabel.Text = $"Saved to data/e2/{safeName}.txt";
			statusLabel.Style.FontColor = new Color( 0.45f, 0.8f, 1f );
		}
	}

	private void SyncActiveTabToEditor()
	{
		if ( tabs.Count == 0 ) return;
		activeIndex = Math.Clamp( activeIndex, 0, tabs.Count - 1 );
		var tab = tabs[activeIndex];
		if ( codeEntry.IsValid() ) codeEntry.Text = tab.Code ?? "";
		if ( saveNameEntry.IsValid() ) saveNameEntry.Text = tab.FileName ?? SanitizeFileName( tab.Title );
		onCodeChanged?.Invoke( tab.Code ?? "" );
		RefreshValidationAndGutter();
	}

	private void RefreshValidationAndGutter()
	{
		var code = ActiveCode ?? "";
		int errorLine = -1;
		string msg;
		bool ok;
		try
		{
			var p = E2Parser.Parse( code );
			msg = $"OK • {p.Header.Name} ({p.Header.Inputs.Count} in, {p.Header.Outputs.Count} out, {p.Header.Persists.Count} persist)";
			ok = true;
			if ( headerBadge.IsValid() ) headerBadge.Text = p.Header.Name;
		}
		catch ( Exception ex )
		{
			msg = ex.Message;
			ok = false;
			if ( msg.StartsWith( "Line " ) )
			{
				var colon = msg.IndexOf( ':' );
				if ( colon > 5 ) int.TryParse( msg.Substring( 5, colon - 5 ), out errorLine );
			}
		}

		if ( statusLabel.IsValid() )
		{
			statusLabel.Text = msg;
			statusLabel.Style.FontColor = ok ? new Color( 0.3f, 0.9f, 0.54f ) : new Color( 1f, 0.38f, 0.38f );
		}

		var lineCount = Math.Max( 1, code.Split( '\n' ).Length );
		if ( statsLabel.IsValid() )
			statsLabel.Text = $"{lineCount} lines • {code.Length} chars";

		if ( gutter.IsValid() )
		{
			gutter.DeleteChildren( true );
			int maxShown = Math.Min( lineCount, 42 );
			for ( int i = 1; i <= maxShown; i++ )
			{
				var ln = gutter.AddChild<Label>();
				ln.Text = i.ToString();
				ln.Style.Set(
					"font-family: Consolas; font-size: 13px; line-height: 15px; " +
					(i == errorLine ? "color: #ff5c5c; font-weight: 700;" : "color: rgba(255, 255, 255, 0.32);")
				);
			}
		}
	}

	public void CommitAndClose()
	{
		if ( tabs.Count > 0 && codeEntry.IsValid() )
		{
			tabs[activeIndex].Code = codeEntry.Text ?? "";
			onCodeChanged?.Invoke( tabs[activeIndex].Code );
		}
		Close();
	}

	public void Close()
	{
		if ( tabs.Count > 0 && codeEntry.IsValid() )
		{
			tabs[activeIndex].Code = codeEntry.Text ?? "";
			onCodeChanged?.Invoke( tabs[activeIndex].Code );
		}
		if ( codeEntry.IsValid() ) codeEntry.Blur();
		if ( filterEntry.IsValid() ) filterEntry.Blur();
		if ( saveNameEntry.IsValid() ) saveNameEntry.Blur();
		if ( overlay.IsValid() ) overlay.Delete( true );
		if ( host.IsValid() ) host.Destroy();
		host = null;
		overlay = null;
		tabBar = null;
		fileList = null;
		gutter = null;
		codeEntry = null;
		filterEntry = null;
		saveNameEntry = null;
		statusLabel = null;
		statsLabel = null;
		headerBadge = null;
	}

	public static string ExtractChipName( string code )
	{
		if ( string.IsNullOrWhiteSpace( code ) ) return "generic";
		foreach ( var raw in code.Split( '\n' ) )
		{
			var t = raw.Trim();
			if ( t.StartsWith( "@name ", StringComparison.OrdinalIgnoreCase ) )
			{
				var n = t.Substring( 6 ).Trim();
				if ( !string.IsNullOrEmpty( n ) ) return n;
			}
		}
		return "generic";
	}

	private static string SanitizeFileName( string raw )
	{
		if ( string.IsNullOrWhiteSpace( raw ) ) return "chip";
		var sb = new System.Text.StringBuilder();
		foreach ( var c in raw.Trim() )
		{
			if ( char.IsLetterOrDigit( c ) || c == '_' || c == '-' ) sb.Append( c );
			else if ( c == ' ' ) sb.Append( '_' );
		}
		return sb.ToString().ToLowerInvariant();
	}
}
