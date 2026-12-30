[Title( "Wire Camera" )]
[ClassName( "ent_wirecamera" )]
[SignalOutput( Name = "Camera", Default = true )]
public sealed class WireCameraComponent : Component
{
	[Sync, Property] public float FOV { get; set; } = 90f;
	private WireNode wire;
	private SceneCamera sceneCamera;

	[SignalInput( Name = "FOV" )]
	public void SetFOV( float value ) => wire?.ReceiveSignal( "FOV", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputFloat( "FOV", v => FOV = Math.Clamp( v, 10f, 150f ), FOV );
		wire.RegisterOutput( "Self", "gameobject" );
		wire.TriggerOutput( "Self", GameObject );
		wire.OverlayProvider = () => $"Wire Camera ({FOV:0.#}°) • Connect Self to a Camera Screen";
	}

	public SceneCamera GetSceneCamera()
	{
		sceneCamera ??= new SceneCamera
		{
			World = Scene.SceneWorld,
			FieldOfView = FOV,
			ZFar = 10000,
			ZNear = 1,
		};

		sceneCamera.FieldOfView = Math.Clamp( FOV, 10f, 150f );
		// Local +Z points away from the mounting surface.
		var model = GetComponent<Prop>()?.Model;
		var lens = Vector3.Up * 2f;
		if ( model is not null )
		{
			var box = model.Bounds;
			lens = new Vector3( box.Center.x, box.Center.y, box.Maxs.z + 0.5f );
		}
		sceneCamera.Position = WorldTransform.PointToWorld( lens );
		sceneCamera.Rotation = WorldRotation * Rotation.FromPitch( -90f );
		return sceneCamera;
	}
}
