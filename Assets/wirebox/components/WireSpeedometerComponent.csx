[Title( "Wire Speedometer" )]
[ClassName( "ent_wirespeedometer" )]
public sealed class WireSpeedometerComponent : Component
{
	private WireNode wire;

	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Analog( Default = true )]
	public SignalOutput Speed { get; set; } = new();

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "Speed", "float" );
		wire.RegisterOutput( "X", "float" );
		wire.RegisterOutput( "Y", "float" );
		wire.RegisterOutput( "Z", "float" );
		wire.RegisterOutput( "Velocity", "vector3" );
		wire.RegisterOutput( "Pitch", "float" );
		wire.RegisterOutput( "Yaw", "float" );
		wire.RegisterOutput( "Roll", "float" );
		wire.RegisterOutput( "AngularVelocity", "vector3" );
		wire.OverlayProvider = () =>
		{
			var rigid = GetComponent<Rigidbody>();
			var speed = rigid.IsValid() ? rigid.Velocity.Length : 0f;
			return $"Speedometer: {speed:0.#}";
		};
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		var rigid = GetComponent<Rigidbody>();
		if ( !rigid.IsValid() ) return;

		var vel = rigid.Velocity;
		if ( Networking.IsHost ) Speed.Emit( this, vel.Length );

		wire.TriggerOutput( "Speed", vel.Length );
		wire.TriggerOutput( "X", vel.x );
		wire.TriggerOutput( "Y", vel.y );
		wire.TriggerOutput( "Z", vel.z );
		wire.TriggerOutput( "Velocity", vel );

		var angVel = rigid.AngularVelocity;
		wire.TriggerOutput( "Pitch", angVel.x );
		wire.TriggerOutput( "Yaw", angVel.y );
		wire.TriggerOutput( "Roll", angVel.z );
		wire.TriggerOutput( "AngularVelocity", angVel );
	}
}
