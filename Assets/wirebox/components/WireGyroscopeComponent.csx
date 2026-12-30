[Title( "Wire Gyroscope" )]
[ClassName( "ent_wiregyroscope" )]
public sealed class WireGyroscopeComponent : Component
{
	[Sync, Property] public bool Out180 { get; set; } = false;
	private WireNode wire;

	[Property, Sync( SyncFlags.FromHost ), Hide, Order( 1 ), SignalOutput.Analog( Default = true )]
	public SignalOutput Pitch { get; set; } = new();

	[Property, Sync( SyncFlags.FromHost ), Hide, Order( 2 ), SignalOutput.Analog]
	public SignalOutput Yaw { get; set; } = new();

	[Property, Sync( SyncFlags.FromHost ), Hide, Order( 3 ), SignalOutput.Analog]
	public SignalOutput Roll { get; set; } = new();

	private float FormatAngle( float deg )
	{
		deg = Angles.NormalizeAngle( deg );
		return Out180 ? deg : (deg < 0f ? deg + 360f : deg);
	}

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "Pitch", "float" );
		wire.RegisterOutput( "Yaw", "float" );
		wire.RegisterOutput( "Roll", "float" );
		wire.RegisterOutput( "Angle", "angle" );
		wire.RegisterOutput( "Rotation", "rotation" );
		wire.OverlayProvider = () =>
		{
			var a = WorldRotation.Angles();
			return $"Gyroscope: P:{FormatAngle( a.pitch ):0.#} Y:{FormatAngle( a.yaw ):0.#} R:{FormatAngle( a.roll ):0.#}";
		};
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		var raw = WorldRotation.Angles();
		var angle = new Angles( FormatAngle( raw.pitch ), FormatAngle( raw.yaw ), FormatAngle( raw.roll ) );
		if ( Networking.IsHost )
		{
			Pitch.Emit( this, angle.pitch );
			Yaw.Emit( this, angle.yaw );
			Roll.Emit( this, angle.roll );
		}

		var outAng = wire.GetOutput( "Angle" );
		if ( outAng is not null && outAng.value is Angles oldValue && oldValue.Equals( angle ) ) return;

		wire.TriggerOutput( "Pitch", angle.pitch );
		wire.TriggerOutput( "Yaw", angle.yaw );
		wire.TriggerOutput( "Roll", angle.roll );
		wire.TriggerOutput( "Angle", angle );
		wire.TriggerOutput( "Rotation", WorldRotation );
	}
}
