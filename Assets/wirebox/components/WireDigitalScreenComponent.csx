using Sandbox.UI;

[Title( "Wire Digital Screen" )]
[ClassName( "ent_wiredigitalscreen" )]
public sealed class WireDigitalScreenComponent : Component
{
	[Sync( SyncFlags.FromHost )] public string ValueString { get; set; } = "0";
	[Sync( SyncFlags.FromHost ), Property] public string LabelPrefix { get; set; } = "Wire Screen: ";

	private WireNode wire;
	private GameObject mount;
	private Sandbox.WorldPanel display;
	private Panel container;
	private Label labelPanel;
	private Label valuePanel;
	private Model screenModel;
	private string lastLabel;
	private string lastValue;

	[SignalInput( Name = "Value", Default = true )]
	public void SetValue( float value ) => wire?.ReceiveSignal( "Text", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputString( "Label", v => { if ( !IsProxy ) LabelPrefix = v; }, LabelPrefix );
		wire.RegisterInputString( "Text", v => { if ( !IsProxy ) ValueString = v; }, ValueString );
		wire.OverlayProvider = () => $"{LabelPrefix}{ValueString}";
	}

	// Build a local (non-networked) WorldPanel on each client so remote players
	// never fight host network transforms and late-loading mount:// models rebuild cleanly.
	protected override void OnUpdate()
	{
		if ( !Scene.Camera.IsValid() ) return;

		var model = GetComponent<Prop>()?.Model ?? GetComponent<ModelRenderer>()?.Model;
		if ( model is null || model.IsError ) return;

		if ( model != screenModel || !display.IsValid() )
		{
			Cleanup();
			var layout = WireSpawner.GetScreenLayout( model );
			mount = new GameObject( false, "Wire Digital Display" );
			mount.NetworkMode = NetworkMode.Never;
			mount.Parent = GameObject;
			mount.LocalTransform = new Transform( layout.Position, layout.Rotation );
			display = mount.AddComponent<Sandbox.WorldPanel>();
			display.PanelSize = layout.Size / Sandbox.UI.WorldPanel.ScreenToWorldScale;
			display.RenderScale = display.PanelSize.x / 1024f;
			display.Lighting = false;
			display.InteractionRange = 0;
			mount.Enabled = true;
			screenModel = model;
		}

		var root = display.GetPanel();
		if ( !root.IsValid() ) return;

		if ( !container.IsValid() )
		{
			root.DeleteChildren( true );
			container = root.AddChild<Panel>();
			container.Style.Set( "width: 100%; height: 100%; background-color: rgba(10, 16, 22, 0.92); flex-direction: column; align-items: center; justify-content: center; padding: 32px; pointer-events: none;" );

			labelPanel = container.AddChild<Label>();
			labelPanel.Style.Set( "width: 100%; text-align: center; font-size: 56px; font-weight: 600; color: #ffffff; margin-bottom: 16px;" );

			valuePanel = container.AddChild<Label>();
			valuePanel.Style.Set( "width: 100%; text-align: center; font-size: 88px; font-weight: 700; color: #4de8ff;" );

			lastLabel = null;
			lastValue = null;
		}

		var curLabel = LabelPrefix ?? "";
		var curValue = ValueString ?? "";
		if ( lastLabel != curLabel )
		{
			lastLabel = curLabel;
			labelPanel.Text = curLabel;
		}
		if ( lastValue != curValue )
		{
			lastValue = curValue;
			valuePanel.Text = curValue;
		}
	}

	void Cleanup()
	{
		if ( mount.IsValid() ) mount.Destroy();
		mount = null;
		display = null;
		container = null;
		labelPanel = null;
		valuePanel = null;
		screenModel = null;
		lastLabel = null;
		lastValue = null;
	}

	protected override void OnDisabled() => Cleanup();

	protected override void OnDestroy()
	{
		Cleanup();
		base.OnDestroy();
	}
}
