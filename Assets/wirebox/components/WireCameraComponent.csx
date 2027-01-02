[Title( "Wire Camera" )]
[ClassName( "ent_wirecamera" )]
[SignalOutput( Name = "Camera", Default = true )]
public sealed class WireCameraComponent : Component
{
	[Sync( SyncFlags.FromHost ), Property] public float FOV { get; set; } = 90f;
	private WireNode wire;
	private SceneCamera sceneCamera;

	[SignalInput( Name = "FOV" )]
	public void SetFOV( float value ) => wire?.ReceiveSignal( "FOV", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputFloat( "FOV", v => { if ( !IsProxy ) FOV = Math.Clamp( v, 10f, 150f ); }, FOV );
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
		var model = GetComponent<Prop>()?.Model ?? GetComponent<ModelRenderer>()?.Model;
		var forwardLens = model is not null && (
			WireSpawner.IsMountPath( model.Name ) ||
			model.Name.Equals( "entities/camera/model/camera_entity.vmdl", StringComparison.OrdinalIgnoreCase ) ||
			model.Name.Equals( "models/sbox/office/studio_light_projector/studio_light_projector.vmdl", StringComparison.OrdinalIgnoreCase )
		);
		if ( forwardLens )
		{
			// Mounted Source 1 cameras and base s&box camera/projector props face local +X.
			var box = model.Bounds;
			var lens = new Vector3( box.Maxs.x + 0.5f, box.Center.y, box.Center.z );
			sceneCamera.Position = WorldTransform.PointToWorld( lens );
			sceneCamera.Rotation = WorldRotation;
		}
		else
		{
			// Native Wirebox chips sit on local -Z, so local +Z points away from the mounting surface.
			var lens = Vector3.Up * 2f;
			if ( model is not null )
			{
				var box = model.Bounds;
				lens = new Vector3( box.Center.x, box.Center.y, box.Maxs.z + 0.5f );
			}
			sceneCamera.Position = WorldTransform.PointToWorld( lens );
			sceneCamera.Rotation = WorldRotation * Rotation.FromPitch( -90f );
		}
		return sceneCamera;
	}
}
