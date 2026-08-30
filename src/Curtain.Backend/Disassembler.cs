using System.Text;

namespace Curtain.Backend;

// Prints compiled bytecode in a form a person can read. `curtain compile`
// uses this to show what the compiler made of a pattern.
public static class Disassembler
{
    public static string Print(BytecodeProgram program)
    {
        StringBuilder output = new StringBuilder();

        output.AppendLine($"{program.Chunks.Count} chunks, "
            + $"{program.InstructionCount()} instructions, "
            + $"{program.Fires.Count} fire sites");

        for (int i = 0; i < program.Chunks.Count; i++)
        {
            output.AppendLine();
            output.Append(PrintChunk(program, program.Chunks[i], i));
        }

        return output.ToString();
    }

    public static string PrintChunk(BytecodeProgram program, Chunk chunk, int index)
    {
        StringBuilder output = new StringBuilder();

        output.AppendLine($"chunk {index}  {chunk.Name}   ({chunk.LocalCount} locals)");

        for (int i = 0; i < chunk.Code.Count; i++)
        {
            Instr instruction = chunk.Code[i];

            string line = $"  {i,4}  {instruction.Op,-16}";
            string note = Explain(program, chunk, instruction);

            if (note.Length > 0)
            {
                line = line + $" {instruction.A,-4} ; {note}";
            }
            else if (TakesArgument(instruction.Op))
            {
                line = line + $" {instruction.A}";
            }

            output.AppendLine(line);
        }

        return output.ToString();
    }

    // The comment on the right of the listing — what the bare number means.
    private static string Explain(BytecodeProgram program, Chunk chunk, Instr instruction)
    {
        switch (instruction.Op)
        {
            case OpCode.PushConst:
                if (instruction.A < chunk.Constants.Count)
                {
                    return chunk.Constants[instruction.A].ToString();
                }
                return string.Empty;

            case OpCode.LoadProp:
            case OpCode.StoreProp:
            case OpCode.CallBuiltin:
                if (instruction.A < chunk.Names.Count)
                {
                    return chunk.Names[instruction.A];
                }
                return string.Empty;

            case OpCode.CallPattern:
            case OpCode.SpawnFiber:
                if (instruction.A < program.Chunks.Count)
                {
                    return program.Chunks[instruction.A].Name;
                }
                return string.Empty;

            case OpCode.Fire:
            {
                if (instruction.A >= program.Fires.Count)
                {
                    return string.Empty;
                }

                FireSpec spec = program.Fires[instruction.A];
                string type = spec.BulletTypeName ?? "bullet";
                string properties = string.Join(", ", spec.PropertyNames);

                string note = $"{type} {{ {properties} }}";

                if (spec.OnSpawnChunk >= 0)
                {
                    note = note + " + on spawn";
                }

                return note;
            }

            case OpCode.Jump:
            case OpCode.JumpIfFalse:
            case OpCode.JumpIfFalseKeep:
            case OpCode.JumpIfTrueKeep:
                return $"-> {instruction.A}";

            default:
                return string.Empty;
        }
    }

    private static bool TakesArgument(OpCode op)
    {
        return op == OpCode.LoadLocal
            || op == OpCode.StoreLocal
            || op == OpCode.Turn;
    }
}
