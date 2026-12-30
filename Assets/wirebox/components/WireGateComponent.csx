// Sandbox discovers ports per component type. Only attach the sockets that
// exist on this gate; e.g. a Constant has neither and a Negate only has A.
[Title( "Gate Input A" )]
public sealed class WireGateInputA : Component
{
	[SignalInput( Name = "A", Default = true )]
	public void SetA( float value ) => GetComponent<WireNode>()?.ReceiveSignal( "A", value );
}

[Title( "Gate Input B" )]
public sealed class WireGateInputB : Component
{
	[SignalInput( Name = "B" )]
	public void SetB( float value ) => GetComponent<WireNode>()?.ReceiveSignal( "B", value );
}

[Title( "Wire Gate" )]
[ClassName( "ent_wiregate" )]
public sealed class WireGateComponent : Component, Component.IPressable
{
	[Sync, Property] public string GateType { get; set; } = "Add";
	[Sync] public string DebugText { get; set; } = "";
	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Analog( Default = true )]
	public SignalOutput Out { get; set; } = new();

	private WireNode wire;
	private int constantValue = 3;
	private float storedFloat = 0;
	private GameObject storedEnt;
	private float[] storedRAM;

	public static Dictionary<string, string[]> GetGates()
	{
		return new Dictionary<string, string[]>
		{
			["Math"] = ["Constant", "Add", "Subtract", "Multiply", "Divide", "Mod", "Negate", "Absolute", "Sin", "Cos"],
			["Logic"] = ["Not", "And", "Or", "GreaterThan", "LessThan", "Equal"],
			["Comparison"] = ["Max", "Min", "Clamp"],
			["Time"] = ["Delta", "TimeNow", "Smoother"],
			["Entity"] = ["Position", "Velocity", "Owner"],
			["Memory"] = ["Latch", "D-Latch", "Toggle", "RAM", "Incrementor"],
		};
	}

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.OverlayProvider = () => $"Gate: {GateType}{DebugText}";
		RebuildGate();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void UpdateGate( string newGateType )
	{
		if ( !GetGates().Values.Any( group => group.Contains( newGateType ) ) ) return;
		if ( Networking.IsHost && GateType == newGateType ) return;
		GateType = newGateType;
		storedFloat = 0;
		storedRAM = null;
		storedEnt = null;
		DebugText = "";
		RebuildGate();
	}

	void RebuildGate()
	{
		wire ??= GameObject.GetOrAddComponent<WireNode>();
		var oldInputs = wire.inputs;
		wire.inputs = new();
		wire.inputHandlers.Clear();

		InitializeGate();
		if ( Networking.IsHost )
		{
			if ( wire.inputs.ContainsKey( "A" ) ) GameObject.GetOrAddComponent<WireGateInputA>();
			else GetComponent<WireGateInputA>()?.Destroy();
			if ( wire.inputs.ContainsKey( "B" ) ) GameObject.GetOrAddComponent<WireGateInputB>();
			else GetComponent<WireGateInputB>()?.Destroy();
		}
		if ( GateType != "Constant" && GateType != "Owner" )
			wire.TriggerOutput( "Out", WireNode.GetDefaultValueFromType( GetOutputType() ) );

		// Replace each subscription in place on every peer. A second RPC would
		// disconnect the newly created port rather than the old subscription.
		foreach ( var old in oldInputs.Values )
		{
			var next = wire.GetInput( old.inputName );
			if ( next is null || old.connectedOutputObj is not WireOutput source || !source.entity.IsValid() )
			{
				wire.Detach( old, true );
				continue;
			}
			next.AttachRope = old.AttachRope;
			wire.Detach( old, false );
			next.connectedOutputObj = source;
			next.value = source.value;
			source.connected.Add( next );
		}
		foreach ( var port in wire.inputs.Values )
		{
			if ( port.connectedOutputObj is WireOutput source )
				wire.TriggerInput( port.inputName, source.value );
		}
	}

	void UpdateChipMaterialGroup()
	{
		var renderer = GetComponent<ModelRenderer>();
		if ( !renderer.IsValid() || renderer.Model is null ) return;
		if ( !renderer.Model.Name.Contains( "chip_rectangle.vmdl" ) ) return;

		var allGates = GetGates();
		int idx = 1;
		if ( GateType == "Constant" ) idx = 6;
		else if ( allGates["Math"].Contains( GateType ) ) idx = 2;
		else if ( allGates["Logic"].Contains( GateType ) ) idx = 3;
		else if ( allGates["Comparison"].Contains( GateType ) ) idx = 4;
		else if ( allGates["Time"].Contains( GateType ) ) idx = 5;

		if ( idx < renderer.Model.MaterialGroupCount )
			renderer.MaterialGroup = renderer.Model.GetMaterialGroupName( idx );
	}

	string GetOutputType()
	{
		if ( GateType == "Owner" ) return "gameobject";
		if ( GateType is "Position" or "Velocity" ) return "vector3";
		if ( GateType is "Toggle" or "Not" or "And" or "Or" or "GreaterThan" or "LessThan" or "Equal" ) return "bool";
		if ( GateType is "Latch" or "D-Latch" or "Add" or "Subtract" ) return "any";
		return "float";
	}

	void InitializeGate()
	{
		wire ??= GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "Out", GetOutputType() );
		UpdateChipMaterialGroup();

		var inputs = wire.inputs;
		string[] ah = ["A", "B", "C", "D", "E", "F", "G", "H"];

		if ( GateType == "Add" )
		{
			Action<object> handler = _ =>
			{
				if ( inputs["A"].value is Vector3 )
					wire.TriggerOutput( "Out", inputs["A"].AsVector3() + inputs["B"].AsVector3() + inputs["C"].AsVector3() + inputs["D"].AsVector3() + inputs["E"].AsVector3() + inputs["F"].AsVector3() + inputs["G"].AsVector3() + inputs["H"].AsVector3() );
				else
					wire.TriggerOutput( "Out", inputs["A"].AsFloat() + inputs["B"].AsFloat() + inputs["C"].AsFloat() + inputs["D"].AsFloat() + inputs["E"].AsFloat() + inputs["F"].AsFloat() + inputs["G"].AsFloat() + inputs["H"].AsFloat() );
			};
			foreach ( var n in ah ) wire.RegisterInputAny( n, handler );
		}
		else if ( GateType == "Subtract" )
		{
			Action<object> handler = _ =>
			{
				if ( inputs["A"].value is Vector3 )
					wire.TriggerOutput( "Out", inputs["A"].AsVector3() - inputs["B"].AsVector3() - inputs["C"].AsVector3() - inputs["D"].AsVector3() - inputs["E"].AsVector3() - inputs["F"].AsVector3() - inputs["G"].AsVector3() - inputs["H"].AsVector3() );
				else
					wire.TriggerOutput( "Out", inputs["A"].AsFloat() - inputs["B"].AsFloat() - inputs["C"].AsFloat() - inputs["D"].AsFloat() - inputs["E"].AsFloat() - inputs["F"].AsFloat() - inputs["G"].AsFloat() - inputs["H"].AsFloat() );
			};
			foreach ( var n in ah ) wire.RegisterInputAny( n, handler );
		}
		else if ( GateType == "Multiply" )
		{
			Action<float> handler = _ =>
			{
				float res = 1f;
				foreach ( var inp in inputs.Values.Where( x => x.IsDriven() ) ) res *= inp.AsFloat();
				wire.TriggerOutput( "Out", res );
			};
			foreach ( var n in ah ) wire.RegisterInputFloat( n, handler );
		}
		else if ( GateType == "Divide" )
		{
			Action<float> handler = _ => { var b = inputs["B"].AsFloat(); wire.TriggerOutput( "Out", b == 0 ? 0f : inputs["A"].AsFloat() / b ); };
			wire.RegisterInputFloat( "A", handler );
			wire.RegisterInputFloat( "B", handler );
		}
		else if ( GateType == "Mod" )
		{
			Action<float> handler = _ => { var b = inputs["B"].AsFloat(); wire.TriggerOutput( "Out", b == 0 ? 0f : inputs["A"].AsFloat() % b ); };
			wire.RegisterInputFloat( "A", handler );
			wire.RegisterInputFloat( "B", handler );
		}
		else if ( GateType == "Sin" ) wire.RegisterInputFloat( "A", v => wire.TriggerOutput( "Out", MathF.Sin( v ) ) );
		else if ( GateType == "Cos" ) wire.RegisterInputFloat( "A", v => wire.TriggerOutput( "Out", MathF.Cos( v ) ) );
		else if ( GateType == "Absolute" ) wire.RegisterInputFloat( "A", v => wire.TriggerOutput( "Out", MathF.Abs( v ) ) );
		else if ( GateType == "Negate" ) wire.RegisterInputFloat( "A", v => wire.TriggerOutput( "Out", -v ) );
		else if ( GateType == "Delta" ) wire.RegisterInputFloat( "A", v => { wire.TriggerOutput( "Out", v - storedFloat ); storedFloat = v; } );
		else if ( GateType == "Not" ) wire.RegisterInputBool( "A", v => wire.TriggerOutput( "Out", !v ) );
		else if ( GateType == "And" )
		{
			Action<bool> handler = _ => wire.TriggerOutput( "Out", inputs.Values.All( i => !i.IsDriven() || i.AsBool() ) );
			foreach ( var n in ah ) wire.RegisterInputBool( n, handler );
		}
		else if ( GateType == "Or" )
		{
			Action<bool> handler = _ => wire.TriggerOutput( "Out", inputs.Values.Any( i => i.AsBool() ) );
			foreach ( var n in ah ) wire.RegisterInputBool( n, handler );
		}
		else if ( GateType == "GreaterThan" )
		{
			Action<float> handler = _ => wire.TriggerOutput( "Out", inputs["A"].AsFloat() > inputs["B"].AsFloat() );
			wire.RegisterInputFloat( "A", handler );
			wire.RegisterInputFloat( "B", handler );
		}
		else if ( GateType == "LessThan" )
		{
			Action<float> handler = _ => wire.TriggerOutput( "Out", inputs["A"].AsFloat() < inputs["B"].AsFloat() );
			wire.RegisterInputFloat( "A", handler );
			wire.RegisterInputFloat( "B", handler );
		}
		else if ( GateType == "Equal" )
		{
			Action<float> handler = _ => wire.TriggerOutput( "Out", inputs["A"].AsFloat().AlmostEqual( inputs["B"].AsFloat() ) );
			wire.RegisterInputFloat( "A", handler );
			wire.RegisterInputFloat( "B", handler );
		}
		else if ( GateType == "Constant" )
		{
			DebugText = $" value: {constantValue}";
			wire.TriggerOutput( "Out", constantValue );
		}
		else if ( GateType == "Min" )
		{
			Action<float> handler = _ =>
			{
				var conn = inputs.Values.Where( x => x.IsDriven() );
				float res = conn.FirstOrDefault()?.AsFloat() ?? 0f;
				foreach ( var x in conn ) res = MathF.Min( res, x.AsFloat() );
				wire.TriggerOutput( "Out", res );
			};
			foreach ( var n in ah ) wire.RegisterInputFloat( n, handler );
		}
		else if ( GateType == "Max" )
		{
			Action<float> handler = _ =>
			{
				var conn = inputs.Values.Where( x => x.IsDriven() );
				float res = conn.FirstOrDefault()?.AsFloat() ?? 0f;
				foreach ( var x in conn ) res = MathF.Max( res, x.AsFloat() );
				wire.TriggerOutput( "Out", res );
			};
			foreach ( var n in ah ) wire.RegisterInputFloat( n, handler );
		}
		else if ( GateType == "Clamp" )
		{
			Action<float> handler = _ =>
			{
				var min = inputs["Min"].AsFloat();
				var max = inputs["Max"].AsFloat();
				wire.TriggerOutput( "Out", Math.Clamp( inputs["Value"].AsFloat(), MathF.Min( min, max ), MathF.Max( min, max ) ) );
			};
			wire.RegisterInputFloat( "Min", handler );
			wire.RegisterInputFloat( "Max", handler );
			wire.RegisterInputFloat( "Value", handler );
		}
		else if ( GateType == "Smoother" )
		{
			wire.RegisterInputFloat( "A", _ => { } );
			wire.RegisterInputFloat( "Rate", _ => { }, 1f );
			wire.RegisterInputBool( "Clk", _ =>
			{
				var a = inputs["A"].AsFloat();
				if ( a > storedFloat ) storedFloat = MathF.Min( a, storedFloat + inputs["Rate"].AsFloat() );
				else if ( a < storedFloat ) storedFloat = MathF.Max( a, storedFloat - inputs["Rate"].AsFloat() );
				wire.TriggerOutput( "Out", storedFloat );
			} );
		}
		else if ( GateType == "Owner" )
		{
			var connection = GetComponent<Ownable>()?.Owner ?? GameObject.Network.Owner;
			var owner = Scene.GetAllComponents<Player>().FirstOrDefault( p => connection != null && p.Network.Owner == connection );
			wire.TriggerOutput( "Out", owner.IsValid() ? owner.GameObject : null );
		}
		else if ( GateType == "Position" || GateType == "Velocity" )
		{
			wire.RegisterInputGameObject( "Ent", v => storedEnt = v );
		}
		else if ( GateType == "Latch" )
		{
			wire.RegisterInputAny( "Value", _ => { } );
			wire.RegisterInputBool( "Write", v => { if ( v ) wire.TriggerOutput( "Out", inputs["Value"].value ); } );
		}
		else if ( GateType == "D-Latch" )
		{
			Action<object> handler = _ => { if ( inputs["On"].AsBool() ) wire.TriggerOutput( "Out", inputs["Value"].value ); };
			wire.RegisterInputAny( "Value", handler );
			wire.RegisterInputAny( "On", handler );
		}
		else if ( GateType == "Toggle" )
		{
			wire.RegisterInputBool( "Toggle", v =>
			{
				if ( v )
				{
					storedFloat = MathF.Abs( storedFloat - 1f ) < 0.01f ? 0f : 1f;
					wire.TriggerOutput( "Out", storedFloat > 0.01f );
				}
			} );
		}
		else if ( GateType == "RAM" )
		{
			storedRAM ??= new float[32768];
			wire.RegisterInputFloat( "Address", v => { var a = (int)v; if ( a is >= 0 and < 32768 ) wire.TriggerOutput( "Out", storedRAM[a] ); } );
			wire.RegisterInputFloat( "Value", _ => { } );
			wire.RegisterInputBool( "Write", v => { var a = (int)inputs["Address"].AsFloat(); if ( v && a is >= 0 and < 32768 ) { storedRAM[a] = inputs["Value"].AsFloat(); wire.TriggerOutput( "Out", storedRAM[a] ); } } );
			wire.RegisterInputBool( "Reset", v => { if ( v ) { storedRAM = new float[32768]; wire.TriggerOutput( "Out", 0f ); } } );
		}
		else if ( GateType == "Incrementor" )
		{
			wire.RegisterInputBool( "Increment", v => { if ( v ) { storedFloat++; wire.TriggerOutput( "Out", storedFloat ); } } );
			wire.RegisterInputBool( "Decrement", v => { if ( v ) { storedFloat--; wire.TriggerOutput( "Out", storedFloat ); } } );
			wire.RegisterInputBool( "Reset", v => { if ( v ) { storedFloat = 0; wire.TriggerOutput( "Out", storedFloat ); } } );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		if ( GateType == "TimeNow" ) wire.TriggerOutput( "Out", Time.Now );
		else if ( GateType == "Position" ) wire.TriggerOutput( "Out", storedEnt.IsValid() ? storedEnt.WorldPosition : Vector3.Zero );
		else if ( GateType == "Velocity" ) wire.TriggerOutput( "Out", storedEnt.IsValid() ? (storedEnt.GetComponent<Rigidbody>()?.Velocity ?? Vector3.Zero) : Vector3.Zero );
		if ( Networking.IsHost ) Out.Emit( this, WireInput.Number( wire.GetOutput( "Out" ).value ) );
	}

	bool IPressable.CanPress( IPressable.Event e ) => GateType == "Constant";

	[Rpc.Broadcast]
	public void PressConstant( GameObject presser, bool decrement )
	{
		if ( !presser.IsValid() || presser.Network.Owner != Rpc.Caller || GateType != "Constant" ) return;
		constantValue += decrement ? -1 : 1;
		DebugText = $" value: {constantValue}";
		wire?.TriggerOutput( "Out", constantValue );
	}

	bool IPressable.Press( IPressable.Event e )
	{
		PressConstant( e.Source.GameObject, Input.Down( "run" ) );
		return true;
	}
}
