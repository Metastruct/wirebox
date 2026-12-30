[Title( "Wire Ranger" )]
[ClassName( "ent_wireranger" )]
public sealed class WireRangerComponent : Component
{
	[Sync, Property] public float Length { get; set; } = 100;
	[Sync, Property] public bool HitWater { get; set; } = false;
	[Sync, Property] public bool HitWorld { get; set; } = true;
	[Sync, Property] public bool HitPlayers { get; set; } = true;
	[Sync, Property] public bool ShowBeam { get; set; } = true;
	[Sync, Property] public bool DefaultZero { get; set; } = true;

	private WireNode wire;
	private Vector3 beamStart;
	private Vector3 beamEnd;

	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Analog( Default = true )]
	public SignalOutput Distance { get; set; } = new();

	[SignalInput( Name = "Length", Default = true )]
	public void SetLength( float value ) => wire?.ReceiveSignal( "Length", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputFloat( "Length", v => Length = v, Length );
		wire.RegisterInputBool( "HitWater", v => HitWater = v, HitWater );
		wire.RegisterInputBool( "HitWorld", v => HitWorld = v, HitWorld );
		wire.RegisterInputBool( "HitPlayers", v => HitPlayers = v, HitPlayers );
		wire.RegisterInputBool( "ShowBeam", v => ShowBeam = v, ShowBeam );
		wire.RegisterInputBool( "DefaultZero", v => DefaultZero = v, DefaultZero );

		wire.RegisterOutput( "Distance", "float" );
		wire.RegisterOutput( "Hit", "bool" );
		wire.RegisterOutput( "X", "float" );
		wire.RegisterOutput( "Y", "float" );
		wire.RegisterOutput( "Z", "float" );
		wire.RegisterOutput( "Position", "vector3" );
		wire.RegisterOutput( "Normal", "vector3" );
		wire.RegisterOutput( "Entity", "gameobject" );
		wire.RegisterOutput( "EntityID", "int" );
		wire.RegisterOutput( "Angles", "angle" );
		wire.RegisterOutput( "Velocity", "vector3" );
		wire.OverlayProvider = () => $"Ranger (Length: {Length:0.#})";
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		var tr = DoTrace();
		if ( Networking.IsHost ) Distance.Emit( this, tr.Hit ? tr.Distance : DefaultZero ? 0f : Length );

		wire.TriggerOutput( "Hit", tr.Hit );

		var hitGo = tr.Hit && tr.GameObject.IsValid() ? tr.GameObject : null;
		wire.TriggerOutput( "Entity", hitGo );
		wire.TriggerOutput( "EntityID", hitGo is not null ? hitGo.Id.GetHashCode() : 0 );
		wire.TriggerOutput( "Angles", hitGo is not null ? hitGo.WorldRotation.Angles() : Angles.Zero );
		wire.TriggerOutput( "Velocity", hitGo is not null ? (hitGo.GetComponentInParent<Rigidbody>()?.Velocity ?? Vector3.Zero) : Vector3.Zero );

		if ( !tr.Hit && DefaultZero )
		{
			wire.TriggerOutput( "Distance", 0f );
			wire.TriggerOutput( "X", 0f );
			wire.TriggerOutput( "Y", 0f );
			wire.TriggerOutput( "Z", 0f );
			wire.TriggerOutput( "Position", Vector3.Zero );
			wire.TriggerOutput( "Normal", Vector3.Zero );
		}
		else
		{
			wire.TriggerOutput( "Distance", tr.Hit ? tr.Distance : Length );
			wire.TriggerOutput( "X", tr.EndPosition.x );
			wire.TriggerOutput( "Y", tr.EndPosition.y );
			wire.TriggerOutput( "Z", tr.EndPosition.z );
			wire.TriggerOutput( "Position", tr.EndPosition );
			wire.TriggerOutput( "Normal", tr.Normal );
		}
	}

	private SceneTraceResult DoTrace()
	{
		var rigid = GetComponent<Rigidbody>();
		var zSize = rigid.IsValid() && rigid.PhysicsBody.IsValid() ? rigid.PhysicsBody.GetBounds().Size.z : 4f;
		var offset = WorldRotation.Up * zSize;
		beamStart = WorldPosition + offset;
		var trace = Scene.Trace.Ray( beamStart, beamStart + WorldRotation.Up * Length )
			.UseHitboxes()
			.WithAnyTags( "solid", "npc", "glass", "player" )
			.WithoutTags( "debris" )
			.IgnoreGameObjectHierarchy( GameObject )
			.Size( 2 );

		if ( !HitPlayers ) trace = trace.WithoutTags( "player" );
		if ( !HitWater ) trace = trace.WithoutTags( "water" );
		if ( !HitWorld ) trace = trace.IgnoreStatic();

		var tr = trace.Run();
		beamEnd = tr.EndPosition;
		return tr;
	}

	protected override void OnUpdate()
	{
		if ( ShowBeam && Length > 0 ) DebugOverlay.Line( beamStart, beamEnd, Color.Red );
	}
}
