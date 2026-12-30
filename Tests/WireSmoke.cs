// sbox-cli --call run_csharp method body. Run in a local, single-player play copy.
if ( !Game.IsPlaying || !Networking.IsHost || Connection.All.Count() > 1 )
	throw new InvalidOperationException( "Start a solo play session first." );

var objects = new List<GameObject>();
var failures = new List<string>();
var prefix = $"wire-test-{Guid.NewGuid():N}-";
string ObjectCode( string name )
{
	var go = new GameObject( true, prefix + name );
	objects.Add( go );
	return $"Game.ActiveScene.GetAllObjects(true).First(o => o.Name == \"{go.Name}\")";
}

string Run( string code ) => Game.Scripting.Run<string>( code );
void Check( string name, string code )
{
	try
	{
		var result = Run( code );
		if ( result != "ok" ) failures.Add( $"{name}: {result}" );
	}
	catch ( Exception e ) { failures.Add( $"{name}: {e.Message}" ); }
}

try
{
	Check( "placement", $$"""
		var target = {{ObjectCode( "mount" )}};
		var fallback = "models/wirebox/katlatze/button.vmdl";
		var normals = new Vector3[] { Vector3.Up, Vector3.Down, Vector3.Right, new Vector3( 1, 0, 1 ).Normal, new Vector3( 1, 2, 0.2f ).Normal };
		foreach ( var name in WireSpawner.Models().Keys )
		{
			var path = "models/wirebox/" + name + ".vmdl";
			var model = WireSpawner.ResolveModel( path, fallback );
			if ( model.IsError || model.Name != path ) return "missing model: " + path;
			foreach ( var normal in normals )
			{
				var point = new ToolMode.SelectionPoint
				{
					GameObject = target,
					LocalTransform = new Transform( Vector3.Zero, Rotation.LookAt( normal ) )
				};
				for ( int turn = 0; turn < 4; turn++ )
				{
					var tx = WireSpawner.Placement( model, point, turn );
					if ( tx.Rotation.Up.Dot( normal ) < 0.9999f ) return "tilted: " + name;
					var clearance = tx.Position.Dot( normal ) + model.PhysicsBounds.Mins.z;
					if ( clearance < 0f || clearance > 0.1f ) return "bad clearance: " + name;
				}
			}
		}
		return "ok";
		""" );
	var gates = Run( "return string.Join(\",\", WireGateComponent.GetGates().Values.SelectMany(v => v));" ).Split( ',' );
	foreach ( var name in gates )
	{
		Check( name, $$"""
			var go = {{ObjectCode( name )}};
			go.Enabled = false;
			var gate = go.AddComponent<WireGateComponent>();
			gate.GateType = "{{name}}";
			go.Enabled = true;
			var node = go.GetComponent<WireNode>();
			foreach ( var port in node.inputs.Values )
			{
				if ( port.type == "gameobject" ) node.TriggerInput( port.inputName, go );
				else if ( port.type == "bool" ) node.TriggerInput( port.inputName, true );
				else node.TriggerInput( port.inputName, 1f );
			}
			return node.GetOutput( "Out" ) == null ? "missing output" : "ok";
			""" );
	}

	var setup = $$"""
		var source = {{ObjectCode( "source" )}}.AddComponent<WireNode>();
		source.RegisterOutput( "Out", "float" );
		var gate = {{ObjectCode( "gate" )}}.AddComponent<WireGateComponent>();
		var node = gate.GameObject.GetComponent<WireNode>();
		""";
	Check( "rewire", setup + """

		source.WireConnect( node.GameObject, "Out", "A" );
		for ( int i = 1; i <= 8; i++ ) source.TriggerOutput( "Out", i );
		if ( WireInput.Number( node.GetOutput( "Out" ).value ) != 8f ) return "lost change";
		gate.UpdateGate( "Multiply" );
		if ( source.GetOutput( "Out" ).connected.Count != 1 ) return "duplicate subscription";
		if ( WireInput.Number( node.GetOutput( "Out" ).value ) != 8f ) return "lost input";
		node.DisconnectInput( "A", true );
		if ( source.GetOutput( "Out" ).connected.Count != 0 ) return "leaked subscription";
		gate.UpdateGate( "Smoother" );
		source.WireConnect( node.GameObject, "Out", "Rate" );
		node.DisconnectInput( "Rate", true );
		return node.GetInput( "Rate" ).AsFloat() == 1f ? "ok" : "lost default";
		""" );

	Check( "re-enable", $$"""
		var source = {{ObjectCode( "driver" )}}.AddComponent<WireNode>();
		source.RegisterOutput( "Out", "float" );
		source.TriggerOutput( "Out", 7f );
		var go = {{ObjectCode( "forcer" )}};
		var forcer = go.AddComponent<WireForcerComponent>();
		source.WireConnect( go, "Out", "Length" );
		go.Enabled = false;
		go.Enabled = true;
		source.TriggerOutput( "Out", 12f );
		if ( forcer.Length != 12f ) return "lost driver";
		go.GetComponent<WireNode>().DisconnectInput( "Length", true );
		if ( source.GetOutput( "Out" ).connected.Count != 0 ) return "stale input";
		return forcer.Length == 100f ? "ok" : "lost original length";
		""" );
	var target = ObjectCode( "receiver" );
	var buttonObject = ObjectCode( "button" );
	Check( "native inputs", $$"""
		var button = {{buttonObject}}.AddComponent<WireButtonComponent>();
		var gate = {{ObjectCode( "native" )}}.AddComponent<WireGateComponent>();
		var receiver = {{target}}.AddComponent<WireForcerComponent>();
		button.Pressed.Connections.Add( new SignalConnection { Target = gate.GameObject.GetComponent<WireGateInputA>(), Input = "SetA" } );
		button.Pressed.Connections.Add( new SignalConnection { Target = gate.GameObject.GetComponent<WireGateInputB>(), Input = "SetB" } );
		gate.Out.Connections.Add( new SignalConnection { Target = receiver, Input = "SetForce" } );
		button.On = true;
		button.Pressed.Emit( button, true );
		var node = gate.GameObject.GetComponent<WireNode>();
		return WireInput.Number( node.GetOutput( "Out" ).value ) == 2f ? "ok" : "expected 1 + 1";
		""" );
	await Task.Delay( 250, cancellationToken );
	Check( "native output", $$"""
		var force = {{target}}.GetComponent<WireForcerComponent>().Force;
		{{buttonObject}}.GetComponent<WireButtonComponent>().On = false;
		return force == 2f ? "ok" : $"expected 2, received {force}";
		""" );
	await Task.Delay( 250, cancellationToken );
	Check( "native release", $$"""
		var force = {{target}}.GetComponent<WireForcerComponent>().Force;
		return force == 0f ? "ok" : $"expected 0, received {force}";
		""" );
	var camera = ObjectCode( "camera" );
	var monitor = ObjectCode( "monitor" );
	var screenObject = objects.Last();
	Check( "camera link", $$"""
		var camera = {{camera}};
		var screen = {{monitor}};
		camera.WorldPosition = Game.ActiveScene.Camera.WorldPosition + Vector3.Up * 500;
		screen.WorldPosition = camera.WorldPosition + Vector3.Right * 50;
		camera.AddComponent<Prop>().Model = Model.Load( "models/wirebox/katlatze/apc.vmdl" );
		var source = camera.AddComponent<WireCameraComponent>();
		var lens = source.GetSceneCamera();
		if ( lens.Rotation.Forward.Dot( camera.WorldRotation.Up ) < 0.999f ) return "lens faces sideways";
		if ( lens.Position.z <= camera.WorldPosition.z + camera.GetComponent<Prop>().Model.Bounds.Maxs.z ) return "lens inside housing";
		var receiver = screen.AddComponent<WireCameraScreenComponent>();
		screen.AddComponent<Prop>().Model = Model.Load( "models/wirebox/fasteroid/gate4x2.vmdl" );
		camera.GetComponent<WireNode>().WireConnect( screen, "Self", "Camera" );
		return receiver.CameraEntity == source ? "ok" : "camera not assigned";
		""" );
	await Task.Delay( 300, cancellationToken );
	var display = screenObject.GetComponentInChildren<Sandbox.WorldPanel>()?.GetPanel()?.Children.FirstOrDefault();
	if ( display?.Style.BackgroundImage is null ) failures.Add( "camera: no frame on display" );
	Check( "camera disconnect", $$"""
		var screen = {{monitor}};
		screen.GetComponent<WireNode>().DisconnectInput( "Camera", true );
		return screen.GetComponent<WireCameraScreenComponent>().CameraEntity.IsValid() ? "still linked" : "ok";
		""" );
	await Task.Delay( 100, cancellationToken );
	if ( display?.Style.BackgroundImage is not null ) failures.Add( "camera: stale frame after disconnect" );
	return new { GatesExercised = gates.Length, Failures = failures };
}
finally
{
	foreach ( var go in objects ) if ( go.IsValid() ) go.Destroy();
}
