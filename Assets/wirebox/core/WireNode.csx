public sealed class WireInput
{
	public object value = 0;
	public object defaultValue;
	public GameObject entity;
	public string inputName;
	public string type;
	public object connectedOutputObj;
	public bool signalDriven;
	public bool IsDriven() => signalDriven || connectedOutputObj != null;
	public WireCable AttachRope { get; set; }

	public WireInput( GameObject entity, string inputName, string type, object def = null )
	{
		this.entity = entity;
		this.inputName = inputName;
		this.type = type;
		value = def ?? WireNode.GetDefaultValueFromType( type );
		defaultValue = value;
	}

	// Breen cannot bind Convert's boxed overloads. Keep gate reads and callbacks consistent.
	public static float Number( object raw )
	{
		if ( raw is float f ) return f;
		if ( raw is int i ) return i;
		if ( raw is bool b ) return b ? 1f : 0f;
		if ( raw is Vector3 v ) return v.Length;
		if ( raw is string s && float.TryParse( s, out var n ) ) return n;
		return 0f;
	}

	public static bool State( object raw )
	{
		if ( raw is GameObject go ) return go.IsValid();
		if ( raw is string s && bool.TryParse( s, out var b ) ) return b;
		return !Number( raw ).AlmostEqual( 0f );
	}

	public float AsFloat() => Number( value );
	public bool AsBool() => State( value );
	public Vector3 AsVector3()
	{
		if ( value is Vector3 valueVec3 ) return valueVec3;
		if ( value is float valueFloat ) return new Vector3( valueFloat, valueFloat, valueFloat );
		if ( value is int valueInt ) return new Vector3( valueInt, valueInt, valueInt );
		if ( value is Angles valueAng ) return valueAng.Forward;
		if ( value is Rotation valueRot ) return valueRot.Forward;
		return Vector3.Zero;
	}
}

public sealed class WireOutput
{
	public object value = 0;
	public GameObject entity;
	public string outputName;
	public string type;
	public List<WireInput> connected = new();
	public int depth;

	public WireOutput( GameObject entity, string outputName, string type )
	{
		this.entity = entity;
		this.outputName = outputName;
		this.type = type;
		value = WireNode.GetDefaultValueFromType( type );
	}
}

/// <summary>
/// Core wire port component attached to every wired entity.
/// Uses sealed Component composition so s&box's .csx compiler (Breen) compiles cleanly.
/// </summary>
public sealed class WireNode : Component
{
	public Dictionary<string, Action<object>> inputHandlers = new();
	public Dictionary<string, WireInput> inputs = new();
	public Dictionary<string, WireOutput> outputs = new();
	public Func<string> OverlayProvider;

	public string GetOverlayText() => OverlayProvider is not null ? OverlayProvider() : "";

	public static object GetDefaultValueFromType( string type )
	{
		return type switch
		{
			"bool" => false,
			"int" => 0,
			"float" => 0.0f,
			"string" => "",
			"vector3" => Vector3.Zero,
			"angle" => Angles.Zero,
			"rotation" => Rotation.Identity,
			"gameobject" => null,
			_ => false,
		};
	}

	public void RegisterOutput( string name, string type )
	{
		if ( outputs.TryGetValue( name, out var output ) )
			output.type = type;
		else
			outputs[name] = new WireOutput( GameObject, name, type );
	}

	public void ClearOutputs()
	{
		foreach ( var output in outputs.Values )
		{
			foreach ( var input in output.connected.ToArray() )
			{
				if ( !input.entity.IsValid() ) continue;
				var node = input.entity.GetComponent<WireNode>();
				if ( node.IsValid() && node != this && input.connectedOutputObj == output )
					node.DisconnectInputLocal( input.inputName );
			}
			output.connected.Clear();
		}
		outputs.Clear();
	}

	public WireInput GetInput( string inputName ) => inputs.TryGetValue( inputName, out var input ) ? input : null;
	public WireOutput GetOutput( string outputName ) => outputs.TryGetValue( outputName, out var output ) ? output : null;

	public string[] GetInputNames( bool withValues = false )
	{
		return !withValues
			? inputs.Keys.ToArray()
			: inputs.Keys.Select( key =>
			{
				var type = inputs[key].type;
				if ( type == "string" ) return $"{key} [{type}]: \"{inputs[key].value}\"";
				return $"{key} [{type}]: {inputs[key].value}";
			} ).ToArray();
	}

	public string[] GetOutputNames( bool withValues = false )
	{
		return !withValues
			? outputs.Keys.ToArray()
			: outputs.Keys.Select( key =>
			{
				var type = outputs[key].type;
				if ( type == "string" ) return $"{key} [{type}]: \"{outputs[key].value}\"";
				return $"{key} [{type}]: {outputs[key].value}";
			} ).ToArray();
	}

	// A dedicated Wirebox cable takes precedence if both systems target a port.
	public void ReceiveSignal( string inputName, float value )
	{
		var input = GetInput( inputName );
		if ( input is null || input.connectedOutputObj != null ) return;
		if ( input.signalDriven && Equals( input.value, value ) ) return;
		input.signalDriven = true;
		TriggerInput( inputName, value );
	}

	public void TriggerInput( string inputName, object value )
	{
		if ( !inputs.TryGetValue( inputName, out var input ) ) return;
		input.value = value;
		if ( inputHandlers.TryGetValue( inputName, out var handler ) )
			handler( value );
	}

	public void TriggerOutput( string outputName, object value )
	{
		var output = GetOutput( outputName );
		if ( output is null ) return;
		if ( Equals( output.value, value ) ) return;

		// Bound recursive feedback, not independent changes within the same tick.
		if ( output.depth >= 4 ) return;
		output.value = value;
		if ( output.connected.Count == 0 ) return;
		output.depth++;
		try
		{
			foreach ( var input in output.connected.ToArray() )
			{
				if ( !input.entity.IsValid() || input.connectedOutputObj != output ) continue;
				var node = input.entity.GetComponent<WireNode>();
				if ( node.IsValid() ) node.TriggerInput( input.inputName, output.value );
			}
		}
		finally { output.depth--; }
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.HostOnly )]
	public void WireConnect( GameObject inputEnt, string outputName, string inputName )
	{
		if ( !inputEnt.IsValid() ) return;
		var inputNode = inputEnt.GetComponent<WireNode>();
		if ( !inputNode.IsValid() ) return;

		var input = inputNode.GetInput( inputName );
		var output = GetOutput( outputName );
		if ( input is null || output is null ) return;

		if ( input.connectedOutputObj == output ) return;
		inputNode.Detach( input, true );

		input.signalDriven = false;
		input.connectedOutputObj = output;
		output.connected.Add( input );
		inputNode.TriggerInput( input.inputName, output.value );
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.HostOnly )]
	public void DisconnectInput( string inputName, bool destroyRope = true )
	{
		DisconnectInputLocal( inputName, destroyRope );
	}

	public void DisconnectInputLocal( string inputName, bool destroyRope = true )
	{
		if ( !inputs.TryGetValue( inputName, out var input ) ) return;

		if ( input.connectedOutputObj is null && input.AttachRope is null ) return;
		Detach( input, destroyRope );
		TriggerInput( input.inputName, input.defaultValue );
	}

	public void Detach( WireInput input, bool destroyRope )
	{
		if ( input.connectedOutputObj is WireOutput prevOut )
		{
			prevOut.connected.Remove( input );
			input.connectedOutputObj = null;
		}
		if ( input.AttachRope != null )
		{
			if ( destroyRope ) input.AttachRope.Destroy();
			input.AttachRope = null;
		}
	}

	// OnEnabled registers callbacks again. Sources still reference the original
	// input, and its default predates any changes made by a wire.
	void RegisterInput( string name, string type, object def )
	{
		if ( !inputs.ContainsKey( name ) )
			inputs[name] = new WireInput( GameObject, name, type, def );
	}

	public void RegisterInputFloat( string inputName, Action<float> handler, float def = 0f )
	{
		inputHandlers[inputName] = value => handler( WireInput.Number( value ) );
		RegisterInput( inputName, "float", def );
	}

	public void RegisterInputBool( string inputName, Action<bool> handler, bool def = false )
	{
		inputHandlers[inputName] = value => handler( WireInput.State( value ) );
		RegisterInput( inputName, "bool", def );
	}

	public void RegisterInputInt( string inputName, Action<int> handler, int def = 0 )
	{
		inputHandlers[inputName] = value => handler( (int)WireInput.Number( value ) );
		RegisterInput( inputName, "int", def );
	}

	public void RegisterInputString( string inputName, Action<string> handler, string def = "" )
	{
		inputHandlers[inputName] = value =>
		{
			if ( value is GameObject go ) handler( go.IsValid() ? go.Name : "null" );
			else if ( value is Vector3 v ) handler( $"[{v.x:0.#},{v.y:0.#},{v.z:0.#}]" );
			else if ( value is float f ) handler( f.ToString( "0.###" ) );
			else handler( value?.ToString() ?? "" );
		};
		RegisterInput( inputName, "string", def );
	}

	public void RegisterInputGameObject( string inputName, Action<GameObject> handler, GameObject def = null )
	{
		inputHandlers[inputName] = value => handler( value is GameObject go ? go : null );
		RegisterInput( inputName, "gameobject", def );
	}

	public void RegisterInputAny( string inputName, Action<object> handler, object def = null )
	{
		inputHandlers[inputName] = handler;
		RegisterInput( inputName, "any", def );
	}

	protected override void OnDestroy()
	{
		foreach ( var kv in inputs.Values.ToArray() )
		{
			Detach( kv, true );
		}
		ClearOutputs();
		base.OnDestroy();
	}
}
