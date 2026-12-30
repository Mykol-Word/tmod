using System;

// runs compiled functions
public sealed partial class LuaThread
{
	private const int MAX_RESERVED = 65536;

	private static readonly string[] COUNT_NAMES = { "initial value", "limit", "step" };

	// runs the innermost function, and those it returns to, until only the given number are left or one yields
	private void Run( int outside )
	{
		var runtime = Runtime;

	enter:
		var frame = frames[frame_count - 1];
		var closure = frame.Closure;
		var prototype = closure.Prototype;
		var code = prototype.Code;
		var constants = prototype.Constants;
		var first = frame.First;
		var position = frame.Position;
		var registers = GetRegisters( frame );
		top = first + prototype.RegisterCount;

		while ( true )
		{
			ref var step = ref code[position++];
			frame.Position = position;

			switch ( step.Op )
			{
				case LuaOp.Move:
					registers[step.A] = registers[step.B];
					break;

				case LuaOp.LoadConstant:
					registers[step.A] = constants[step.C];
					break;

				case LuaOp.LoadNil:
					registers.Slice( step.A, step.B + 1 ).Clear();
					break;

				case LuaOp.GetCapture:
					registers[step.A] = closure.Captures[step.B];
					break;

				case LuaOp.GetSharedCapture:
					registers[step.A] = Open( closure.Captures[step.B] );
					break;

				case LuaOp.SetCapture:
					Open( closure.Captures[step.B] ) = registers[step.A];
					break;

				case LuaOp.NewCell:
					registers[step.A] = LuaValue.Hold( new LuaCell { Value = registers[step.A] } );
					break;

				case LuaOp.GetCell:
					registers[step.A] = Open( registers[step.B] );
					break;

				case LuaOp.SetCell:
					Open( registers[step.A] ) = registers[step.B];
					break;

				case LuaOp.GetGlobal:
				{
					registers[step.A] = closure.Environment.Get( constants[step.C].String, ref step.D );

					if ( registers[step.A].IsNil && closure.Environment.Meta is not null )
					{
						if ( !IndexTo( first + step.A, closure.Environment, constants[step.C]  ) )
							goto enter;

						registers = GetRegisters( frame );
					}
					break;
				}

				case LuaOp.SetGlobal:
					if ( closure.Environment.Meta is null )
					{
						closure.Environment.Set( constants[step.C].String, registers[step.A], ref step.D );
						break;
					}

					SetIndex( closure.Environment, constants[step.C], registers[step.A], UNNAMED );
					registers = GetRegisters( frame );
					break;

				case LuaOp.GetIndex:
				{
					if ( registers[step.B].Reference is LuaTable table )
					{
						var found = table.Get( registers[step.D] );

						if ( !found.IsNil || table.Meta is null )
						{
							registers[step.A] = found;
							break;
						}
					}

					if ( !IndexTo( first + step.A, registers[step.B], registers[step.D]  ) )
						goto enter;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.GetField:
				{
					if ( registers[step.B].Reference is LuaTable table )
					{
						var found = table.Get( constants[step.C].String, ref step.D );

						if ( !found.IsNil || table.Meta is null )
						{
							registers[step.A] = found;
							break;
						}
					}

					if ( !FieldTo( first + step.A, registers[step.B], constants[step.C], ref step.D ) )
						goto enter;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.SetIndex:
				{
					if ( registers[step.A].Reference is LuaTable { Meta: null } table )
					{
						table.Set( registers[step.D], registers[step.B] );
						break;
					}

					SetIndex( registers[step.A], registers[step.D], registers[step.B], 0 );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.SetField:
				{
					if ( registers[step.A].Reference is LuaTable { Meta: null } table )
					{
						table.Set( constants[step.C].String, registers[step.B], ref step.D );
						break;
					}

					SetIndex( registers[step.A], constants[step.C], registers[step.B], 0 );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.GetMethod:
				{
					registers[step.A + 1] = registers[step.B];
					if ( !FieldTo( first + step.A, registers[step.A + 1], constants[step.C], ref step.D ) )
						goto enter;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.NewTable:
					registers[step.A] = new LuaTable( step.B, Math.Min( step.C, MAX_RESERVED ) );
					break;

				case LuaOp.SetList:
					registers[step.A].Table.SetList( step.C, step.D == 0 ? stack.AsSpan( first + step.B, open - first - step.B ) : registers.Slice( step.B, step.D - 1 ) );
					break;

				case LuaOp.Add:
				{
					ref var a = ref registers[step.B];
					ref var b = ref registers[step.D];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number + b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Add, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.AddConstant:
				{
					ref var a = ref registers[step.B];
					ref var b = ref constants[step.C];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number + b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Add, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Subtract:
				{
					ref var a = ref registers[step.B];
					ref var b = ref registers[step.D];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number - b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Subtract, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.SubtractConstant:
				{
					ref var a = ref registers[step.B];
					ref var b = ref constants[step.C];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number - b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Subtract, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Multiply:
				{
					ref var a = ref registers[step.B];
					ref var b = ref registers[step.D];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number * b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Multiply, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.MultiplyConstant:
				{
					ref var a = ref registers[step.B];
					ref var b = ref constants[step.C];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number * b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Multiply, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Divide:
				{
					ref var a = ref registers[step.B];
					ref var b = ref registers[step.D];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number / b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Divide, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.DivideConstant:
				{
					ref var a = ref registers[step.B];
					ref var b = ref constants[step.C];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( a.Number / b.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Divide, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Modulo:
				case LuaOp.Power:
				{
					var op = step.Op;
					ref var a = ref registers[step.B];
					ref var b = ref registers[step.D];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( op == LuaOp.Modulo ? LuaArithmetic.Modulo( a.Number, b.Number ) : Math.Pow( a.Number, b.Number ) );
						break;
					}

					CalculateTo( first + step.A, op, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.ModuloConstant:
				case LuaOp.PowerConstant:
				{
					var op = step.Op - LuaOp.AddConstant + LuaOp.Add;
					ref var a = ref registers[step.B];
					ref var b = ref constants[step.C];

					if ( a.IsNumber && b.IsNumber )
					{
						registers[step.A].SetNumber( op == LuaOp.Modulo ? LuaArithmetic.Modulo( a.Number, b.Number ) : Math.Pow( a.Number, b.Number ) );
						break;
					}

					CalculateTo( first + step.A, op, a, b );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Not:
					registers[step.A] = !registers[step.B].IsTrue;
					break;

				case LuaOp.Negate:
				{
					ref var a = ref registers[step.B];

					if ( a.IsNumber )
					{
						registers[step.A].SetNumber( -a.Number );
						break;
					}

					CalculateTo( first + step.A, LuaOp.Negate, a, a );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Length:
				{
					MeasureTo( first + step.A, registers[step.B] );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Concat:
				{
					JoinTo( first + step.A, first + step.B, step.C );
					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Jump:
					position = step.C;
					break;

				case LuaOp.Loop:
					runtime.Spend();
					position = step.C;
					break;

				case LuaOp.JumpIf:
					if ( registers[step.A].IsTrue )
						position = step.C;
					break;

				case LuaOp.JumpIfNot:
					if ( !registers[step.A].IsTrue )
						position = step.C;
					break;

				case LuaOp.JumpEqual:
				case LuaOp.JumpNotEqual:
				{
					var is_equal = AreEqual( registers[step.A], registers[step.B] );
					registers = GetRegisters( frame );

					if ( is_equal == (step.Op == LuaOp.JumpEqual) )
						position = step.C;
					break;
				}

				case LuaOp.JumpEqualConstant:
					if ( registers[step.A].Equals( constants[step.B] ) )
						position = step.C;
					break;

				case LuaOp.JumpNotEqualConstant:
					if ( !registers[step.A].Equals( constants[step.B] ) )
						position = step.C;
					break;

				case LuaOp.JumpLess:
				{
					ref var a = ref registers[step.A];
					ref var b = ref registers[step.B];
					bool is_met;

					if ( a.IsNumber && b.IsNumber )
					{
						is_met = a.Number < b.Number;
					}
					else
					{
						is_met = IsLess( a, b );
						registers = GetRegisters( frame );
					}

					if ( is_met )
						position = step.C;
					break;
				}

				case LuaOp.JumpNotLess:
				{
					ref var a = ref registers[step.A];
					ref var b = ref registers[step.B];
					bool is_met;

					if ( a.IsNumber && b.IsNumber )
					{
						is_met = a.Number < b.Number;
					}
					else
					{
						is_met = IsLess( a, b );
						registers = GetRegisters( frame );
					}

					if ( !is_met )
						position = step.C;
					break;
				}

				case LuaOp.JumpLessEqual:
				{
					ref var a = ref registers[step.A];
					ref var b = ref registers[step.B];
					bool is_met;

					if ( a.IsNumber && b.IsNumber )
					{
						is_met = a.Number <= b.Number;
					}
					else
					{
						is_met = IsLessEqual( a, b );
						registers = GetRegisters( frame );
					}

					if ( is_met )
						position = step.C;
					break;
				}

				case LuaOp.JumpNotLessEqual:
				{
					ref var a = ref registers[step.A];
					ref var b = ref registers[step.B];
					bool is_met;

					if ( a.IsNumber && b.IsNumber )
					{
						is_met = a.Number <= b.Number;
					}
					else
					{
						is_met = IsLessEqual( a, b );
						registers = GetRegisters( frame );
					}

					if ( !is_met )
						position = step.C;
					break;
				}

				case LuaOp.JumpLessConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? a.Number < constants[step.B].Number : IsLess( registers[step.A], constants[step.B] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpNotLessConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? !(a.Number < constants[step.B].Number) : !IsLess( registers[step.A], constants[step.B] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpLessEqualConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? a.Number <= constants[step.B].Number : IsLessEqual( registers[step.A], constants[step.B] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpNotLessEqualConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? !(a.Number <= constants[step.B].Number) : !IsLessEqual( registers[step.A], constants[step.B] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpMoreConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? a.Number > constants[step.B].Number : IsLess( constants[step.B], registers[step.A] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpNotMoreConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? !(a.Number > constants[step.B].Number) : !IsLess( constants[step.B], registers[step.A] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpMoreEqualConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? a.Number >= constants[step.B].Number : IsLessEqual( constants[step.B], registers[step.A] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.JumpNotMoreEqualConstant:
				{
					ref var a = ref registers[step.A];

					if ( a.IsNumber ? !(a.Number >= constants[step.B].Number) : !IsLessEqual( constants[step.B], registers[step.A] ) )
						position = step.C;

					registers = GetRegisters( frame );
					break;
				}

				case LuaOp.Closure:
					registers[step.A] = Close( prototype.Inner[step.C], closure, registers );
					break;

				case LuaOp.Vararg:
					SpreadTo( first + step.A, frame, step.D - 1 );
					registers = GetRegisters( frame );
					break;

				case LuaOp.Call:
				{
					var slot = first + step.A;
					var count = step.B == 0 ? open - slot - 1 : step.B - 1;

					if ( stack[slot].Reference is LuaNative { Kind: LuaNativeKind.Plain } native )
					{
						CallNative( native, slot, count, step.D - 1 );
						top = first + prototype.RegisterCount;
						registers = stack.AsSpan( first, prototype.RegisterCount );
						break;
					}

					if ( stack[slot].Reference is LuaClosure called )
					{
						Push( called, slot, count, step.D - 1 );
						goto enter;
					}

					Begin( slot, count, step.D - 1 );

					if ( is_yielding )
						return;

					goto enter;
				}

				case LuaOp.TailCall:
				{
					var slot = first + step.A;
					var count = step.B == 0 ? open - slot - 1 : step.B - 1;

					// only a lua function can take this one's place, anything else is done before it returns
					if ( stack[slot].Reference is LuaClosure next )
					{
						stack.AsSpan( slot, count + 1 ).CopyTo( stack.AsSpan( frame.Slot ) );
						var target = frame.Target;
						frame_count--;
						Push( next, frame.Slot, count, frame.Wanted );
						frames[frame_count - 1].Target = target;
						goto enter;
					}

					// the instruction after this one returns the results
					Begin( slot, count, ALL );

					if ( is_yielding )
						return;

					goto enter;
				}

				case LuaOp.Return:
				{
					var start = first + step.A;
					var count = step.B == 0 ? open - start : step.B - 1;

					if ( frame.Target != NONE )
					{
						stack[frame.Target] = count > 0 ? stack[start] : default;
						frame_count--;
						goto enter;
					}

					CopyDown( start, frame.Slot, count );
					frame_count--;
					Finish( frame.Slot, count, frame.Wanted );

					if ( frame_count == outside )
						return;

					goto enter;
				}

				case LuaOp.CountStart:
				{
					StartCount( registers.Slice( step.A, 3 ) );
					var value = registers[step.A].Number;

					if ( registers[step.A + 2].Number > 0 ? value <= registers[step.A + 1].Number : value >= registers[step.A + 1].Number )
						registers[step.A + 3].SetNumber( value );
					else
						position = step.C;
					break;
				}

				case LuaOp.CountNext:
				{
					ref var count = ref registers[step.A];
					var step_size = registers[step.A + 2].Number;
					var value = count.Number + step_size;

					if ( step_size > 0 ? value <= registers[step.A + 1].Number : value >= registers[step.A + 1].Number )
					{
						runtime.Spend();
						count.SetNumber( value );
						registers[step.A + 3].SetNumber( value );
						position = step.C;
					}
					break;
				}

				case LuaOp.EachCall:
				{
					var function = registers[step.A].Reference;

					// going over a table needs no call
					if ( registers[step.A + 1].Reference is LuaTable table && (ReferenceEquals( function, runtime.NextPair ) || ReferenceEquals( function, runtime.NextItem )) )
					{
						GoOn( table, registers[step.A..], step.D, ReferenceEquals( function, runtime.NextPair ) );
						break;
					}

					registers.Slice( step.A, 3 ).CopyTo( registers[(step.A + 3)..] );
					Begin( first + step.A + 3, 2, step.D );

					if ( is_yielding )
						return;

					goto enter;
				}

				case LuaOp.EachNext:
					if ( !registers[step.A + 3].IsNil )
					{
						runtime.Spend();
						registers[step.A + 2] = registers[step.A + 3];
						position = step.C;
					}
					break;

				default:
					throw new InvalidOperationException( $"unknown instruction {step.Op}" );
			}
		}
	}

	// these put what an operator gives in a place on the stack, apart from the loop above to keep its own use of the c# stack small
	private void CalculateTo( int place, LuaOp op, in LuaValue a, in LuaValue b )
	{
		var result = Calculate( op, a, b );
		stack[place] = result;
	}

	// does the same as below for a name, given where it was found last
	private bool FieldTo( int place, in LuaValue target, in LuaValue name, ref ushort known )
	{
		var key = name.String;
		var holder = target.Reference as LuaTable;

		for ( var i = 0; i < MAX_CHAIN && holder is not null; i++ )
		{
			var found = holder.Get( key, ref known );

			if ( !found.IsNil || holder.Meta is null )
			{
				stack[place] = found;
				return true;
			}

			ref readonly var handler = ref holder.Meta.GetIndexHandler();

			if ( handler.IsNil )
			{
				stack[place] = default;
				return true;
			}

			holder = handler.Table;
		}

		return IndexTo( place, target, name );
	}

	// returns false if a lua function was started that puts the value there once it is done
	private bool IndexTo( int place, LuaValue target, in LuaValue key )
	{
		var result = Find( ref target, key, 0, out var handler );

		if ( handler is not LuaClosure closure )
		{
			result = handler is null ? result : Call( handler, target, key );
			stack[place] = result;
			return true;
		}

		var slot = top;
		Reserve( slot + 3 );
		stack[slot + 1] = target;
		stack[slot + 2] = key;
		Push( closure, slot, 2, 1 );
		frames[frame_count - 1].Target = place;
		return false;
	}

	// puts a number of a function's extra arguments on the stack, or all of them if that is negative
	private void SpreadTo( int place, LuaFrame frame, int wanted )
	{
		if ( wanted < 0 )
		{
			wanted = frame.ExtraCount;
			open = place + wanted;
			Reserve( open );
		}

		var copied = Math.Min( wanted, frame.ExtraCount );
		CopyDown( frame.ExtraFirst, place, copied );
		stack.AsSpan( place + copied, wanted - copied ).Clear();
	}

	private void MeasureTo( int place, in LuaValue value )
	{
		var result = GetLength( value );
		stack[place] = result;
	}

	private void JoinTo( int place, int first, int count )
	{
		var result = Join( first, count );
		stack[place] = result;
	}

	// gives a loop the next key and value of a table, from its place in the list or from any key
	private static void GoOn( LuaTable table, Span<LuaValue> loop, int wanted, bool is_any )
	{
		var key = loop[2];
		LuaValue value;

		if ( is_any )
		{
			table.Next( ref key, out value );
		}
		else
		{
			key = key.Number + 1;
			value = table.Get( key );

			if ( value.IsNil )
				key = default;
		}

		loop[3] = key;

		if ( wanted > 1 )
			loop[4] = value;

		if ( wanted > 2 )
			loop.Slice( 5, wanted - 2 ).Clear();
	}

	// returns what a variable that functions share holds
	private static ref LuaValue Open( in LuaValue shared )
	{
		return ref ((LuaCell)shared.Reference).Value;
	}

	// returns a function's registers, which move when the stack grows
	private Span<LuaValue> GetRegisters( LuaFrame frame )
	{
		return stack.AsSpan( frame.First, frame.Prototype.RegisterCount );
	}

	// makes a function value that shares the variables it uses with the function around it
	private static LuaClosure Close( LuaPrototype prototype, LuaClosure outer, Span<LuaValue> registers )
	{
		var captures = prototype.Captures.Length == 0 ? Array.Empty<LuaValue>() : new LuaValue[prototype.Captures.Length];

		for ( var i = 0; i < captures.Length; i++ )
		{
			var (is_register, index) = prototype.Captures[i];
			captures[i] = is_register ? registers[index] : outer.Captures[index];
		}

		return new LuaClosure { Prototype = prototype, Captures = captures, Environment = outer.Environment };
	}

	// checks that a loop counts with numbers
	private static void StartCount( Span<LuaValue> loop )
	{
		for ( var i = 0; i < loop.Length; i++ )
		{
			if ( !loop[i].TryNumber( out var number ) )
				throw new LuaException( $"'for' {COUNT_NAMES[i]} must be a number" );

			loop[i].SetNumber( number );
		}
	}
}
