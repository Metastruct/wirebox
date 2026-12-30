[Title( "Wire Forcer" )]
[ClassName( "ent_wireforcer" )]
public sealed class WireForcerComponent : Component
{
	[Sync, Property] public float Length { get; set; } = 100;
	[Sync, Property] public float Force { get; set; } = 0;
	[Sync, Property] public float OffsetForce { get; set; } = 0;
	[Sync, Property] public float Multiplier { get; set; } = 1f;
	[Sync, Property] public bool ShowBeam { get; set; } = true;
	[Sync, Property] public bool IgnoreMass { get; set; } = true;
	[Sync, Property] public bool Reaction { get; set; } = false;

	private WireNode wire;
	private Vector3 beamStart;
	private Vector3 beamEnd;

	[SignalInput( Name = "Force", Default = true )]
	public void SetForce( float value ) => wire?.ReceiveSignal( "Force", value );

	[SignalInput( Name = "Length" )]
	public void SetLength( float value ) => wire?.ReceiveSignal( "Length", value );

	[SignalInput( Name = "Offset Force" )]
	public void SetOffsetForce( float value ) => wire?.ReceiveSignal( "OffsetForce", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputFloat( "Length", v => Length = v, Length );
		wire.RegisterInputFloat( "Force", v => Force = v, Force );
		wire.RegisterInputFloat( "OffsetForce", v => OffsetForce = v, OffsetForce );
		wire.RegisterInputBool( "ShowBeam", v => ShowBeam = v, ShowBeam );
		wire.OverlayProvider = () => $"Forcer (Force: {Force * Multiplier:0.#}, Length: {Length:0.#})";
	}

	protected override void OnFixedUpdate()
	{
		var tr = DoTrace();
		if ( tr.Hit && tr.Body.IsValid() )
		{
			var selfBody = Reaction ? GetComponent<Rigidbody>()?.PhysicsBody : null;
			if ( Force != 0 )
			{
				var applied = WorldRotation.Up * (Force * Multiplier);
				if ( IgnoreMass ) applied *= tr.Body.Mass;
				tr.Body.ApplyForce( applied );
				if ( selfBody.IsValid() ) selfBody.ApplyForce( -applied );
			}
			if ( OffsetForce != 0 )
			{
				var applied = WorldRotation.Up * (OffsetForce * Multiplier);
				if ( IgnoreMass ) applied *= tr.Body.Mass;
				tr.Body.ApplyForceAt( tr.HitPosition, applied );
				if ( selfBody.IsValid() ) selfBody.ApplyForce( -applied );
			}
		}
	}

	private SceneTraceResult DoTrace()
	{
		var rigid = GetComponent<Rigidbody>();
		var zSize = rigid.IsValid() && rigid.PhysicsBody.IsValid() ? rigid.PhysicsBody.GetBounds().Size.z : 4f;
		var offset = WorldRotation.Up * zSize;
		beamStart = WorldPosition + offset;
		var tr = Scene.Trace.Ray( beamStart, beamStart + WorldRotation.Up * Length )
			.UseHitboxes()
			.WithAnyTags( "solid", "npc", "glass" )
			.WithoutTags( "debris", "player" )
			.IgnoreGameObjectHierarchy( GameObject )
			.Size( 2 )
			.Run();
		beamEnd = tr.EndPosition;
		return tr;
	}

	protected override void OnUpdate()
	{
		if ( ShowBeam && Length > 0 )
			DebugOverlay.Line( beamStart, beamEnd, Force != 0 || OffsetForce != 0 ? Color.Cyan : Color.White.WithAlpha( 0.4f ) );
	}
}
