using Sandbox.UI;

[Title( "Expression 2" )]
[Icon( "code" )]
[ClassName( "wire_expression2" )]
[Group( "Wirebox" )]
public sealed class WireE2Tool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/e2.vmdl";
	public override bool UseSnapGrid => true;
	public override string ReloadAction => "Rotate 90°";

	public static readonly string DefaultCode =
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
		"Sum = A + B\n";

	[Property, Title( "Model" )]
	public string ModelPath { get; set; } = DefaultModel;

	[Hide]
	public string SourceCode { get; set; } = DefaultCode;

	private WireSpawner mount = new();
	private WireE2Editor editor = new();
	private Label sheetStatus;

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => "Place / Update E2 Chip", PlaceOrUpdate );
		RegisterAction( ToolInput.Secondary, () => "Open E2 Editor", OpenEditorFromAim );
	}

	public override void OnControl()
	{
		if ( editor.IsOpen )
		{
			if ( Input.EscapePressed )
			{
				Input.EscapePressed = false;
				editor.Close();
			}
			return;
		}
		base.OnControl();
		mount.Preview( ModelPath, DefaultModel, TraceSelect() );
	}

	protected override void OnDisabled()
	{
		editor.Close();
		base.OnDisabled();
	}

	protected override void OnDestroy()
	{
		editor.Close();
		base.OnDestroy();
	}

	public bool IsEditorOpen() => editor.IsOpen;
	public void OpenEditor() => editor.Open( SourceCode ?? DefaultCode, null, code => { SourceCode = code; RefreshSheetStatus(); } );
	public void CloseEditor() => editor.Close();

	void PlaceOrUpdate()
	{
		if ( editor.IsOpen ) return;
		var point = TraceSelect();
		if ( !point.IsValid() ) return;
		SpawnOrUpdateHost( point, ModelPath, mount.Turns, SourceCode ?? DefaultCode, Input.Down( "run" ) );
		ShootEffects( point );
	}

	void OpenEditorFromAim()
	{
		if ( editor.IsOpen )
		{
			editor.Close();
			return;
		}

		// GMod behavior: right-clicking an existing E2 opens its code in the editor;
		// right-clicking anywhere else opens your current active script.
		string title = null;
		var point = TraceSelect();
		if ( point.IsValid() )
		{
			var e2 = point.GameObject.GetComponentInParent<WireE2Component>( true );
			if ( e2.IsValid() && !string.IsNullOrEmpty( e2.SourceCode ) )
			{
				SourceCode = e2.SourceCode;
				title = e2.ChipName;
			}
		}
		editor.Open( SourceCode ?? DefaultCode, title, code => { SourceCode = code; RefreshSheetStatus(); } );
	}

	private void RefreshSheetStatus()
	{
		if ( !sheetStatus.IsValid() ) return;
		try
		{
			var p = E2Parser.Parse( SourceCode ?? "" );
			sheetStatus.Text = $"OK • {p.Header.Name} ({p.Header.Inputs.Count} in, {p.Header.Outputs.Count} out)";
			sheetStatus.Style.FontColor = new Color( 0.3f, 0.9f, 0.54f );
		}
		catch ( Exception ex )
		{
			sheetStatus.Text = ex.Message;
			sheetStatus.Style.FontColor = new Color( 1f, 0.38f, 0.38f );
		}
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnOrUpdateHost( SelectionPoint point, string modelPath, int turns, string sourceCode, bool forceNew )
	{
		if ( !CanTarget( point ) || !point.IsValid() ) return;

		if ( !forceNew )
		{
			var existing = point.GameObject.GetComponentInParent<WireE2Component>( true );
			if ( existing.IsValid() && CanTarget( existing.GameObject ) && FireToolAction( ToolInput.Primary, updatingExisting: true ) )
			{
				existing.Upload( sourceCode, isFirst: true );
				existing.GameObject.Network.Refresh();
				FirePostToolAction( ToolInput.Primary );
				return;
			}
		}

		if ( !FireToolAction( ToolInput.Primary ) ) return;

		var go = WireSpawner.CreateProp( "Expression 2", modelPath, DefaultModel, turns, point, noWeld: false );
		var e2 = go.AddComponent<WireE2Component>();
		e2.SourceCode = sourceCode ?? DefaultCode;

		ApplyPhysicsProperties( go );
		SetOwner( go );
		go.NetworkSpawn( true, null );
		Track( go );
		AddUndoObject( go, "Expression 2" );
		CheckContraptionStats( point.GameObject );
		FirePostToolAction( ToolInput.Primary );
	}

	public void BuildSettingsSheet( Panel body )
	{
		WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "gate" );

		var group = body.AddChild<Panel>( "sheet-group" );
		var header = group.AddChild<Panel>( "header" );
		var title = header.AddChild<Label>( "title" );
		title.Text = "Expression 2";

		var rows = group.AddChild<Panel>( "rows" );

		sheetStatus = rows.AddChild<Label>();
		sheetStatus.Style.Set( "font-size: 12px; font-weight: 600;" );
		RefreshSheetStatus();

		var openBtn = rows.AddChild<UIButton>();
		openBtn.Icon = "code";
		openBtn.Text = "Open E2 Editor (Right-Click)";
		openBtn.AddEventListener( "onclick", e =>
		{
			OpenEditor();
			e.StopPropagation();
		} );
	}
}
