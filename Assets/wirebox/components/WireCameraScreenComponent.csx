using Sandbox.UI;

[Title( "Wire Camera Screen" )]
[ClassName( "ent_wirecamerascreen" )]
public sealed class WireCameraScreenComponent : Component
{
	[Sync, SignalInput( Name = "Camera", Default = true )]
	public WireCameraComponent CameraEntity { get; set; }

	[SignalInput( Name = "FPS" )]
	public void SetFPS( float value ) => wire?.ReceiveSignal( "FPS", value );
	[Sync, Property] public int FPS { get; set; } = 20;

	private WireNode wire;
	private Texture texture;
	private GameObject mount;
	private Sandbox.WorldPanel display;
	private Panel picture;
	private Label status;
	private Model screenModel;
	private Vector2 resolution;
	private TimeSince timeSinceLastRender = 0;

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputGameObject( "Camera", ent => CameraEntity = ent.IsValid() ? ent.GetComponent<WireCameraComponent>() : null );
		wire.RegisterInputInt( "FPS", val => FPS = Math.Clamp( val, 1, 60 ), FPS );
		wire.OverlayProvider = () => CameraEntity.IsValid() ? $"Camera Screen ({FPS} FPS)" : "Camera Screen • Connect Camera to Self";
	}

	// Props can acquire their renderer after OnEnabled. Use a local display
	// face so the picture doesn't depend on the model's material slots or UVs.
	protected override void OnUpdate()
	{
		if ( !Scene.Camera.IsValid() ) return;
		var model = GetComponent<Prop>()?.Model;
		if ( model is null || model.IsError ) return;
		if ( model != screenModel || !display.IsValid() )
		{
			Cleanup();
			var bounds = model.Bounds;
			var width = MathF.Max( 1f, bounds.Size.y * 0.94f );
			var height = MathF.Max( 1f, bounds.Size.x * 0.94f );
			resolution = new Vector2( 512, Math.Clamp( (int)(512f * height / width), 64, 768 ) );
			mount = new GameObject( false, "Wire Camera Display" );
			mount.NetworkMode = NetworkMode.Never;
			mount.Parent = GameObject;
			mount.LocalTransform = new Transform( new Vector3( bounds.Center.x, bounds.Center.y, bounds.Maxs.z + 0.08f ), Rotation.FromPitch( -90f ) );
			display = mount.AddComponent<Sandbox.WorldPanel>();
			display.PanelSize = new Vector2( width, height ) / Sandbox.UI.WorldPanel.ScreenToWorldScale;
			display.RenderScale = display.PanelSize.x / 1024f;
			display.Lighting = false;
			display.InteractionRange = 0;
			mount.Enabled = true;
			screenModel = model;
		}
		var root = display.GetPanel();
		if ( !root.IsValid() ) return;
		if ( !picture.IsValid() )
		{
			picture = root.AddChild<Panel>();
			picture.Style.Set( "width: 100%; height: 100%; background-color: #101820; background-size: 100% 100%; align-items: center; justify-content: center; pointer-events: none;" );
			status = picture.AddChild<Label>();
			status.Style.Set( "font-size: 22px; font-weight: 600; color: #8edce8;" );
			status.Text = "NO SIGNAL";
			if ( texture is not null ) picture.Style.SetBackgroundImage( texture );
		}
		if ( !CameraEntity.IsValid() && texture is not null ) ReleasePicture();
	}

	protected override void OnPreRender()
	{
		if ( !picture.IsValid() || !CameraEntity.IsValid() || !Scene.Camera.IsValid() ) return;
		if ( Scene.Camera.WorldPosition.Distance( WorldPosition ) > 1024f ) return;
		if ( timeSinceLastRender < 1f / Math.Clamp( FPS, 1, 60 ) ) return;
		timeSinceLastRender = 0;
		// Breen can't invoke TextureBuilder.Create's ReadOnlySpan overload.
		texture ??= Texture.CreateRenderTarget( $"wire-screen-{Id}", ImageFormat.RGBA8888, resolution );
		if ( Graphics.RenderToTexture( CameraEntity.GetSceneCamera(), texture ) )
		{
			picture.Style.SetBackgroundImage( texture );
			status.Text = "";
		}
	}

	void ReleasePicture()
	{
		if ( picture.IsValid() ) picture.Style.SetBackgroundImage( (Texture)null );
		if ( status.IsValid() ) status.Text = "NO SIGNAL";
		texture?.Dispose();
		texture = null;
	}

	void Cleanup()
	{
		ReleasePicture();
		if ( mount.IsValid() ) mount.Destroy();
		mount = null;
		display = null;
		picture = null;
		status = null;
		screenModel = null;
	}

	protected override void OnDisabled() => Cleanup();

	protected override void OnDestroy()
	{
		Cleanup();
		base.OnDestroy();
	}
}
