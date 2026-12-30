[Title( "Wire Weight Scale" )]
[ClassName( "ent_wireweightscale" )]
public sealed class WireWeightScaleComponent : Component
{
	[Sync, Property] public float Length { get; set; } = 40;
	private WireNode wire;
	private float lastWeight;

	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Analog( Default = true )]
	public SignalOutput Weight { get; set; } = new();

	[SignalInput( Name = "Length" )]
	public void SetLength( float value ) => wire?.ReceiveSignal( "Length", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputFloat( "Length", val => Length = val, Length );
		wire.RegisterOutput( "Weight", "float" );
		wire.OverlayProvider = () => $"Weight Scale: {lastWeight:0.#}";
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		var rigid = GetComponent<Rigidbody>();
		var collider = GetComponent<ModelCollider>();
		if ( !rigid.IsValid() || !rigid.PhysicsBody.IsValid() || !collider.IsValid() || collider.Model is null ) return;

		var measuredWeight = 0f;
		var physicsBody = rigid.PhysicsBody;
		var model = collider.Model;
		var box = physicsBody.GetBounds().Grow( -4 ).Translate( WorldRotation.Up * model.Bounds.Size.z );
		box = box.AddPoint( physicsBody.GetBounds().Center + WorldRotation.Up * (Length + model.Bounds.Size.z / 2f) );

		foreach ( GameObject ent in Scene.FindInPhysics( box ) )
		{
			if ( ent == GameObject ) continue;

			if ( ent.GetComponent<Player>() is Player player && player.IsValid() )
			{
				var playerRb = player.GetComponent<Rigidbody>();
				var grav = playerRb.IsValid() && playerRb.PhysicsBody.IsValid() ? playerRb.PhysicsBody.GravityScale : 1f;
				measuredWeight += 100f * grav;
				continue;
			}

			if ( ent.GetComponent<Prop>() is not Prop prop ) continue;
			var rb = prop.GetComponent<Rigidbody>();
			if ( !rb.IsValid() || !rb.PhysicsBody.IsValid() ) continue;
			var body = rb.PhysicsBody;
			if ( body.Velocity.z > 2f ) continue;

			measuredWeight += body.Mass * body.GravityScale;
		}

		lastWeight = measuredWeight;
		if ( Networking.IsHost ) Weight.Emit( this, measuredWeight );
		wire.TriggerOutput( "Weight", measuredWeight );
	}
}
