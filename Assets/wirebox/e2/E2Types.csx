/// <summary>
/// Expression 2 runtime types and value container (1:1 GMod Wiremod semantics:
/// 1-indexed arrays, degree-based angles/trig, dynamic typed tables, wirelink, ranger).
/// </summary>
public enum E2Type
{
	Void,
	Number,
	String,
	Vector,
	Vector2,
	Vector4,
	Angle,
	Entity,
	Array,
	Table,
	Ranger,
	Wirelink
}

public sealed class E2PortDecl
{
	public string Name;
	public E2Type Type;
	public E2PortDecl( string name, E2Type type ) { Name = name; Type = type; }
}

public sealed class E2Header
{
	public string Name = "generic";
	public string Model = "";
	public bool Strict = false;
	public List<E2PortDecl> Inputs = new();
	public List<E2PortDecl> Outputs = new();
	public List<E2PortDecl> Persists = new();
	public HashSet<string> Triggers = new( StringComparer.Ordinal );
	public bool TriggerAll = true;
	public bool TriggerNone = false;
}

public sealed class E2RangerData
{
	public bool Hit;
	public float Distance;
	public Vector3 Position;
	public Vector3 HitNormal;
	public GameObject Entity;
	public bool HitWorld;
	public bool StartSolid;
	public float Fraction;
}

public sealed class E2Wirelink
{
	public GameObject Target;
	public E2Wirelink( GameObject target ) { Target = target; }

	public E2Val Read( string port, E2Type type )
	{
		if ( !Target.IsValid() ) return E2Val.Default( type );
		var node = Target.GetComponent<WireNode>();
		if ( !node.IsValid() ) return E2Val.Default( type );
		var output = node.GetOutput( port );
		if ( output is not null ) return E2Val.FromWireObject( output.value, type );
		var input = node.GetInput( port );
		if ( input is not null ) return E2Val.FromWireObject( input.value, type );
		return E2Val.Default( type );
	}

	public void Write( string port, E2Val val )
	{
		if ( !Target.IsValid() ) return;
		var node = Target.GetComponent<WireNode>();
		if ( !node.IsValid() ) return;
		node.TriggerInput( port, val.ToWireObject() );
	}
}

public sealed class E2Array
{
	// 1-indexed like GMod E2: index 1 maps to list[0].
	public List<E2Val> Items = new();

	public int Count => Items.Count;

	public E2Val Get( int index1, E2Type expected = E2Type.Void )
	{
		if ( index1 < 1 || index1 > Items.Count )
			return expected == E2Type.Void ? E2Val.Zero : E2Val.Default( expected );
		var v = Items[index1 - 1];
		return expected == E2Type.Void ? v : v.ConvertTo( expected );
	}

	public void Set( int index1, E2Val val )
	{
		if ( index1 < 1 || index1 > 16384 ) return;
		while ( Items.Count < index1 ) Items.Add( E2Val.Zero );
		Items[index1 - 1] = val ?? E2Val.Zero;
	}

	public void Push( E2Val val )
	{
		if ( Items.Count < 16384 ) Items.Add( val ?? E2Val.Zero );
	}

	public E2Val Pop()
	{
		if ( Items.Count == 0 ) return E2Val.Zero;
		var last = Items[Items.Count - 1];
		Items.RemoveAt( Items.Count - 1 );
		return last;
	}

	public E2Val Remove( int index1 )
	{
		if ( index1 < 1 || index1 > Items.Count ) return E2Val.Zero;
		var v = Items[index1 - 1];
		Items.RemoveAt( index1 - 1 );
		return v;
	}

	public E2Array Clone()
	{
		var copy = new E2Array();
		foreach ( var item in Items ) copy.Items.Add( item );
		return copy;
	}
}

public sealed class E2Table
{
	public Dictionary<string, E2Val> Map = new( StringComparer.Ordinal );

	public int Count => Map.Count;

	public static string KeyOf( E2Val k )
	{
		if ( k is null ) return "";
		if ( k.Type == E2Type.Number ) return k.AsNumber().ToString( "G15" );
		return k.AsString();
	}

	public E2Val Get( string key, E2Type expected = E2Type.Void )
	{
		if ( Map.TryGetValue( key, out var v ) )
			return expected == E2Type.Void ? v : v.ConvertTo( expected );
		return expected == E2Type.Void ? E2Val.Zero : E2Val.Default( expected );
	}

	public void Set( string key, E2Val val )
	{
		if ( Map.Count >= 16384 && !Map.ContainsKey( key ) ) return;
		Map[key] = val ?? E2Val.Zero;
	}

	public E2Table Clone()
	{
		var copy = new E2Table();
		foreach ( var kv in Map ) copy.Map[kv.Key] = kv.Value;
		return copy;
	}
}

public sealed class E2Val
{
	public E2Type Type;
	public double Num;
	public string Str;
	public Vector3 Vec;
	public Vector2 Vec2;
	public Vector4 Vec4;
	public Angles Ang;
	public GameObject Ent;
	public E2Array Arr;
	public E2Table Tbl;
	public E2RangerData Rng;
	public E2Wirelink WL;

	public static readonly E2Val Zero = FromNumber( 0 );
	public static readonly E2Val One = FromNumber( 1 );
	public static readonly E2Val EmptyString = FromString( "" );
	public static readonly E2Val VoidVal = new E2Val { Type = E2Type.Void };

	public static E2Val FromNumber( double n ) => new E2Val { Type = E2Type.Number, Num = double.IsNaN( n ) || double.IsInfinity( n ) ? 0 : n };
	public static E2Val FromBool( bool b ) => b ? One : Zero;
	public static E2Val FromString( string s ) => new E2Val { Type = E2Type.String, Str = s ?? "" };
	public static E2Val FromVector( Vector3 v ) => new E2Val { Type = E2Type.Vector, Vec = v };
	public static E2Val FromVector2( Vector2 v ) => new E2Val { Type = E2Type.Vector2, Vec2 = v };
	public static E2Val FromVector4( Vector4 v ) => new E2Val { Type = E2Type.Vector4, Vec4 = v };
	public static E2Val FromAngle( Angles a ) => new E2Val { Type = E2Type.Angle, Ang = a };
	public static E2Val FromEntity( GameObject e ) => new E2Val { Type = E2Type.Entity, Ent = e };
	public static E2Val FromArray( E2Array a ) => new E2Val { Type = E2Type.Array, Arr = a ?? new E2Array() };
	public static E2Val FromTable( E2Table t ) => new E2Val { Type = E2Type.Table, Tbl = t ?? new E2Table() };
	public static E2Val FromRanger( E2RangerData r ) => new E2Val { Type = E2Type.Ranger, Rng = r ?? new E2RangerData() };
	public static E2Val FromWirelink( GameObject target ) => new E2Val { Type = E2Type.Wirelink, WL = new E2Wirelink( target ) };

	public static E2Val Default( E2Type t )
	{
		return t switch
		{
			E2Type.Number => Zero,
			E2Type.String => EmptyString,
			E2Type.Vector => FromVector( Vector3.Zero ),
			E2Type.Vector2 => FromVector2( Vector2.Zero ),
			E2Type.Vector4 => FromVector4( Vector4.Zero ),
			E2Type.Angle => FromAngle( Angles.Zero ),
			E2Type.Entity => FromEntity( null ),
			E2Type.Array => FromArray( new E2Array() ),
			E2Type.Table => FromTable( new E2Table() ),
			E2Type.Ranger => FromRanger( new E2RangerData() ),
			E2Type.Wirelink => FromWirelink( null ),
			_ => Zero,
		};
	}

	public static E2Type ParseTypeName( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) ) return E2Type.Number;
		return name.Trim().ToLowerInvariant() switch
		{
			"n" or "number" or "normal" => E2Type.Number,
			"s" or "string" => E2Type.String,
			"v" or "vector" => E2Type.Vector,
			"xv2" or "vector2" => E2Type.Vector2,
			"xv4" or "vector4" => E2Type.Vector4,
			"a" or "angle" => E2Type.Angle,
			"e" or "entity" => E2Type.Entity,
			"r" or "array" => E2Type.Array,
			"t" or "table" => E2Type.Table,
			"xrd" or "ranger" => E2Type.Ranger,
			"xwl" or "wirelink" => E2Type.Wirelink,
			"void" => E2Type.Void,
			_ => E2Type.Number,
		};
	}

	public static string ToWirePortType( E2Type t )
	{
		return t switch
		{
			E2Type.Number => "float",
			E2Type.String => "string",
			E2Type.Vector => "vector3",
			E2Type.Angle => "angle",
			E2Type.Entity => "gameobject",
			E2Type.Wirelink => "gameobject",
			_ => "any",
		};
	}

	public double AsNumber()
	{
		return Type switch
		{
			E2Type.Number => Num,
			E2Type.String => double.TryParse( Str, out var d ) ? d : 0,
			E2Type.Vector => Vec.Length,
			E2Type.Vector2 => Vec2.Length,
			E2Type.Entity => Ent.IsValid() ? 1 : 0,
			E2Type.Ranger => Rng is not null && Rng.Hit ? 1 : 0,
			E2Type.Wirelink => WL is not null && WL.Target.IsValid() ? 1 : 0,
			_ => 0,
		};
	}

	public bool AsBool()
	{
		return Type switch
		{
			E2Type.Number => Num != 0,
			E2Type.String => !string.IsNullOrEmpty( Str ),
			E2Type.Vector => !Vec.IsNearZeroLength,
			E2Type.Vector2 => !Vec2.IsNearZeroLength,
			E2Type.Vector4 => Vec4.x != 0 || Vec4.y != 0 || Vec4.z != 0 || Vec4.w != 0,
			E2Type.Angle => Ang.pitch != 0 || Ang.yaw != 0 || Ang.roll != 0,
			E2Type.Entity => Ent.IsValid(),
			E2Type.Array => Arr is not null && Arr.Count > 0,
			E2Type.Table => Tbl is not null && Tbl.Count > 0,
			E2Type.Ranger => Rng is not null && Rng.Hit,
			E2Type.Wirelink => WL is not null && WL.Target.IsValid(),
			_ => false,
		};
	}

	public string AsString()
	{
		return Type switch
		{
			E2Type.Number => Num.ToString( "0.####" ),
			E2Type.String => Str ?? "",
			E2Type.Vector => $"[{Vec.x:0.##},{Vec.y:0.##},{Vec.z:0.##}]",
			E2Type.Vector2 => $"[{Vec2.x:0.##},{Vec2.y:0.##}]",
			E2Type.Vector4 => $"[{Vec4.x:0.##},{Vec4.y:0.##},{Vec4.z:0.##},{Vec4.w:0.##}]",
			E2Type.Angle => $"[{Ang.pitch:0.##},{Ang.yaw:0.##},{Ang.roll:0.##}]",
			E2Type.Entity => Ent.IsValid() ? Ent.Name : "NULL",
			E2Type.Array => $"array({Arr?.Count ?? 0})",
			E2Type.Table => $"table({Tbl?.Count ?? 0})",
			E2Type.Ranger => Rng is not null && Rng.Hit ? $"ranger({Rng.Distance:0.#})" : "ranger(miss)",
			E2Type.Wirelink => WL is not null && WL.Target.IsValid() ? $"wirelink({WL.Target.Name})" : "wirelink(NULL)",
			_ => "",
		};
	}

	public Vector3 AsVector()
	{
		return Type switch
		{
			E2Type.Vector => Vec,
			E2Type.Vector2 => new Vector3( Vec2.x, Vec2.y, 0f ),
			E2Type.Vector4 => new Vector3( Vec4.x, Vec4.y, Vec4.z ),
			E2Type.Angle => new Vector3( Ang.pitch, Ang.yaw, Ang.roll ),
			E2Type.Number => new Vector3( (float)Num, (float)Num, (float)Num ),
			_ => Vector3.Zero,
		};
	}

	public Angles AsAngle()
	{
		return Type switch
		{
			E2Type.Angle => Ang,
			E2Type.Vector => new Angles( Vec.x, Vec.y, Vec.z ),
			E2Type.Number => new Angles( (float)Num, (float)Num, (float)Num ),
			_ => Angles.Zero,
		};
	}

	public GameObject AsEntity()
	{
		if ( Type == E2Type.Entity ) return Ent;
		if ( Type == E2Type.Wirelink ) return WL?.Target;
		return null;
	}

	public E2Val ConvertTo( E2Type target )
	{
		if ( Type == target ) return this;
		return target switch
		{
			E2Type.Number => FromNumber( AsNumber() ),
			E2Type.String => FromString( AsString() ),
			E2Type.Vector => FromVector( AsVector() ),
			E2Type.Vector2 => Type == E2Type.Vector ? FromVector2( new Vector2( Vec.x, Vec.y ) ) : FromVector2( Vec2 ),
			E2Type.Vector4 => Type == E2Type.Vector ? FromVector4( new Vector4( Vec.x, Vec.y, Vec.z, 0f ) ) : FromVector4( Vec4 ),
			E2Type.Angle => FromAngle( AsAngle() ),
			E2Type.Entity => FromEntity( AsEntity() ),
			E2Type.Array => Type == E2Type.Array ? this : FromArray( new E2Array() ),
			E2Type.Table => Type == E2Type.Table ? this : FromTable( new E2Table() ),
			E2Type.Ranger => Type == E2Type.Ranger ? this : FromRanger( new E2RangerData() ),
			E2Type.Wirelink => FromWirelink( AsEntity() ),
			_ => this,
		};
	}

	public object ToWireObject()
	{
		return Type switch
		{
			E2Type.Number => (float)Num,
			E2Type.String => Str ?? "",
			E2Type.Vector => Vec,
			E2Type.Angle => Ang,
			E2Type.Entity => Ent,
			E2Type.Wirelink => WL?.Target,
			_ => AsString(),
		};
	}

	public static E2Val FromWireObject( object raw, E2Type target )
	{
		if ( raw is null ) return Default( target );
		if ( raw is E2Val ev ) return target == E2Type.Void ? ev : ev.ConvertTo( target );
		if ( raw is float f ) return FromNumber( f ).ConvertTo( target == E2Type.Void ? E2Type.Number : target );
		if ( raw is double d ) return FromNumber( d ).ConvertTo( target == E2Type.Void ? E2Type.Number : target );
		if ( raw is int i ) return FromNumber( i ).ConvertTo( target == E2Type.Void ? E2Type.Number : target );
		if ( raw is bool b ) return FromBool( b ).ConvertTo( target == E2Type.Void ? E2Type.Number : target );
		if ( raw is string s ) return FromString( s ).ConvertTo( target == E2Type.Void ? E2Type.String : target );
		if ( raw is Vector3 v ) return FromVector( v ).ConvertTo( target == E2Type.Void ? E2Type.Vector : target );
		if ( raw is Angles a ) return FromAngle( a ).ConvertTo( target == E2Type.Void ? E2Type.Angle : target );
		if ( raw is Rotation r ) return FromAngle( r.Angles() ).ConvertTo( target == E2Type.Void ? E2Type.Angle : target );
		if ( raw is GameObject go )
		{
			if ( target == E2Type.Wirelink ) return FromWirelink( go );
			return FromEntity( go ).ConvertTo( target == E2Type.Void ? E2Type.Entity : target );
		}
		return Default( target );
	}

	public bool EqualsVal( E2Val other )
	{
		if ( other is null ) return false;
		if ( Type == E2Type.Number && other.Type == E2Type.Number ) return Math.Abs( Num - other.Num ) < 1e-6;
		if ( Type == E2Type.String && other.Type == E2Type.String ) return string.Equals( Str, other.Str, StringComparison.Ordinal );
		if ( Type == E2Type.Vector && other.Type == E2Type.Vector ) return Vec.AlmostEqual( other.Vec, 0.0001f );
		if ( Type == E2Type.Vector2 && other.Type == E2Type.Vector2 ) return Vec2.AlmostEqual( other.Vec2, 0.0001f );
		if ( Type == E2Type.Angle && other.Type == E2Type.Angle ) return MathF.Abs( Ang.pitch - other.Ang.pitch ) < 0.001f && MathF.Abs( Ang.yaw - other.Ang.yaw ) < 0.001f && MathF.Abs( Ang.roll - other.Ang.roll ) < 0.001f;
		if ( Type == E2Type.Entity || other.Type == E2Type.Entity ) return AsEntity() == other.AsEntity();
		return AsString() == other.AsString();
	}
}
