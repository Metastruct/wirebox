[Title( "Wire Light Bridge" )]
[ClassName( "ent_wirelightbridge" )]
public sealed class WireLightBridgeComponent : Component
{
	private WireNode wire;
	private GameObject bridgeEntity;
	private float currentLength = 0;

	[SignalInput( Name = "Length", Default = true )]
	public void SetLength( float value ) => wire?.ReceiveSignal( "Length", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.OverlayProvider = () => $"Light Bridge (Length: {currentLength:0.#})";
		wire.RegisterInputFloat( "Length", length =>
		{
			length = MathF.Round( length, 1 );
			if ( currentLength.AlmostEqual( length, 0.5f ) ) return;

			if ( length < 10f )
			{
				currentLength = 0;
				if ( bridgeEntity.IsValid() ) bridgeEntity.Destroy();
				bridgeEntity = null;
				return;
			}

			currentLength = Math.Clamp( length, 10f, 4096f );
			RebuildBridge( currentLength );
		} );
	}

	private void RebuildBridge( float length )
	{
		if ( IsProxy ) return;
		if ( bridgeEntity.IsValid() ) bridgeEntity.Destroy();

		const float width = 100f;
		const float height = 4f;

		bridgeEntity = new GameObject( true, "wire_lightbridge" )
		{
			Parent = GameObject,
			LocalPosition = new Vector3( length * 0.5f + 4f, 0f, 9.5f ),
			LocalRotation = Rotation.Identity,
			LocalScale = new Vector3( length / 50f, width / 50f, height / 50f ),
		};

		var renderer = bridgeEntity.AddComponent<ModelRenderer>();
		renderer.Model = Model.Cube;
		var mat = Material.Load( "materials/wirebox/katlatze/metal.vmat" );
		if ( mat is not null ) renderer.MaterialOverride = mat;
		renderer.Tint = new Color( 0f, 0.35f, 1f, 0.7f );

		var collider = bridgeEntity.AddComponent<BoxCollider>();
		collider.Scale = new Vector3( 50f, 50f, 50f );

		bridgeEntity.Tags.Add( "solid" );
		bridgeEntity.NetworkSpawn();
	}

	protected override void OnDestroy()
	{
		if ( bridgeEntity.IsValid() ) bridgeEntity.Destroy();
		base.OnDestroy();
	}
}
