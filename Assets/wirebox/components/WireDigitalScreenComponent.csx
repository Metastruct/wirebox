using Sandbox.UI;

public sealed class ScreenData
{
	public Vector3 Position;
	public Rotation Rotation;
	public Vector2 Size;
	public int ScreenTextureIndex;
}

[Title( "Wire Digital Screen" )]
[ClassName( "ent_wiredigitalscreen" )]
public sealed class WireDigitalScreenComponent : Component
{
	[Sync] public string ValueString { get; set; } = "0";
	[Sync, Property] public string LabelPrefix { get; set; } = "Wire Screen: ";
	[Sync] public Sandbox.WorldPanel WorldPanelComponent { get; set; }
	[Sync] public GameObject MountPoint { get; set; }

	private WireNode wire;

	[SignalInput( Name = "Value", Default = true )]
	public void SetValue( float value ) => wire?.ReceiveSignal( "Text", value );
	private Sandbox.UI.WorldPanel worldPanel;
	private Label labelPanel;
	private Label valuePanel;
	private Model model;

	public static readonly Dictionary<string, ScreenData> ScreenDatabase = new()
	{
		["models/television/flatscreen_tv.vmdl"] = new ScreenData
		{
			Position = new Vector3( 0, 0, 2 ),
			Rotation = Rotation.From( new Angles( -90, 0, 0 ) ),
			Size = new Vector2( 50, 30 ),
			ScreenTextureIndex = 1,
		},
		["models/others/monitor/monitor.vmdl"] = new ScreenData
		{
			Position = new Vector3( -0.4f, -0.1f, 17.25f ),
			Rotation = Rotation.From( new Angles( -0.1f, 0, 0 ) ),
			Size = new Vector2( 37, 21 ),
			ScreenTextureIndex = 1,
		},
	};

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputString( "Label", v => LabelPrefix = v, LabelPrefix );
		wire.RegisterInputString( "Text", v => ValueString = v, ValueString );
		wire.OverlayProvider = () => $"{LabelPrefix}{ValueString}";

		model = GetComponent<ModelRenderer>()?.Model;
		if ( !MountPoint.IsValid() && !IsProxy )
		{
			MountPoint = new GameObject( true, "wire_screen_panel" )
			{
				WorldPosition = WorldPosition,
				Parent = GameObject,
			};
			WorldPanelComponent = MountPoint.AddComponent<Sandbox.WorldPanel>();
			MountPoint.NetworkSpawn();
		}
	}

	private void InitializeRenderScreen()
	{
		worldPanel = WorldPanelComponent.GetPanel() as Sandbox.UI.WorldPanel;
		if ( worldPanel is null ) return;

		worldPanel.DeleteChildren( true );
		worldPanel.Style.FlexDirection = FlexDirection.Column;
		worldPanel.Style.JustifyContent = Justify.Center;
		worldPanel.Style.AlignItems = Align.Center;
		worldPanel.Style.BackgroundColor = Color.Black.WithAlpha( 0.85f );

		var widthScale = model is not null ? MathF.Max( 12f, model.Bounds.Size.y ) : 24f;

		labelPanel = worldPanel.AddChild<Label>();
		labelPanel.Text = LabelPrefix;
		labelPanel.Style.Width = widthScale * 8.5f;
		labelPanel.Style.TextAlign = TextAlign.Center;
		labelPanel.Style.FontSize = Length.Pixels( widthScale * 1.25f );
		labelPanel.Style.FontColor = Color.White;

		valuePanel = worldPanel.AddChild<Label>();
		valuePanel.Text = ValueString;
		valuePanel.Style.Width = widthScale * 8.5f;
		valuePanel.Style.TextAlign = TextAlign.Center;
		valuePanel.Style.FontSize = Length.Pixels( widthScale );
		valuePanel.Style.FontColor = Color.Cyan;

		var modelData = model is not null && ScreenDatabase.TryGetValue( model.Name, out var found )
			? found
			: new ScreenData
			{
				Position = new Vector3( 0, 0, model is not null ? model.Bounds.Maxs.z + 0.5f : 2f ),
				Rotation = Rotation.From( new Angles( -90, 0, 0 ) ),
				Size = new Vector2( 24, 16 ),
				ScreenTextureIndex = 0,
			};

		if ( MountPoint.IsValid() )
		{
			MountPoint.WorldPosition = WorldTransform.PointToWorld( modelData.Position );
			MountPoint.WorldRotation = WorldTransform.RotationToWorld( modelData.Rotation );
		}
		WorldPanelComponent.PanelSize = modelData.Size / Sandbox.UI.WorldPanel.ScreenToWorldScale;
	}

	protected override void OnUpdate()
	{
		if ( !WorldPanelComponent.IsValid() || !WorldPanelComponent.GetPanel().IsValid() ) return;
		if ( worldPanel is null || labelPanel is null || !labelPanel.IsValid() )
			InitializeRenderScreen();

		if ( labelPanel is not null && labelPanel.IsValid() ) labelPanel.Text = LabelPrefix;
		if ( valuePanel is not null && valuePanel.IsValid() ) valuePanel.Text = ValueString;
	}
}
