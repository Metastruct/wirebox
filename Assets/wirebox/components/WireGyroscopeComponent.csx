[Title( "Wire Gyroscope" )]
[ClassName( "ent_wiregyroscope" )]
public sealed class WireGyroscopeComponent : Component
{
	private WireNode wire;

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
			return $"Gyroscope: P:{a.pitch:0.#} Y:{a.yaw:0.#} R:{a.roll:0.#}";
		};
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		var angle = WorldRotation.Angles();
		var outAng = wire.GetOutput( "Angle" );
		if ( outAng is not null && outAng.value is Angles oldValue && oldValue.Equals( angle ) ) return;

		wire.TriggerOutput( "Pitch", angle.pitch );
		wire.TriggerOutput( "Yaw", angle.yaw );
		wire.TriggerOutput( "Roll", angle.roll );
		wire.TriggerOutput( "Angle", angle );
		wire.TriggerOutput( "Rotation", WorldRotation );
	}
}
