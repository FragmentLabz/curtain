# Curtain

**A domain-specific language for bullet-hell patterns.**

*Danmaku* (弾幕) means "bullet curtain". Curtain lets you write the curtain instead of building it.

Built for [Syntax Summit 2026](https://syntax-summit.devpost.com/).

---

## The idea

Bullet-hell patterns are hard to author in a general-purpose language, not because
the maths is difficult, but because the *control flow* is. Every bullet is an
independent script that has to pause mid-execution — fire, wait 200ms, turn toward
the player, fire again — and thousands of them run at once, sixty times a second.

In C# that's a state machine per bullet, or a coroutine per bullet, and either way
the pattern you were trying to express is buried under machinery.

In Curtain, you just write it:

```curtain
pattern Spiral {
    var a = 0deg

    repeat 200 {
        fire bullet {
            speed: 120,
            angle: a,
            color: #ff4488
        }

        a += 13deg
        wait 0.05s
    }
}
```

That is the whole spiral. It reads like a description of the pattern because it *is*
a description of the pattern.

## Why this needs a compiler and a VM

`wait` is the reason this project has the architecture it has.

A tree-walking interpreter evaluates by recursing down the AST on the host language's
call stack. To suspend one there, you would have to suspend a C# stack frame mid-recursion
and resume it next frame — for every one of several thousand live bullets.

A bytecode VM makes this trivial. A suspended script *is* just an instruction pointer and
a small value stack: a few hundred bytes you can put down and pick up whenever you like.
So Curtain compiles to bytecode, and every bullet gets its own lightweight **fiber**.

```
source ──lexer──▶ tokens ──parser──▶ AST ──analysis──▶ typed AST
                                                            │
                                                         codegen
                                                            │
                                                            ▼
                                                        bytecode ──▶ VM (fibers)
```

Everything left of the bytecode is a compiler. Everything right of it is an interpreter.
That is not a marketing claim — it's the same shape as CPython, Lua and the CLR.

## Status

Front end complete through parsing. **Nothing executes yet** — there is no
interpreter and no renderer, so no bullets appear on screen. That starts once
semantic analysis lands.

| Stage | State |
|---|---|
| Source spans & diagnostics renderer | ✅ done |
| Lexer (incl. unit and colour literals) | ✅ done |
| Parser → AST | ✅ done |
| Semantic analysis & type checking | 🔜 next |
| Tree-walking backend (safety net) | ⬜ |
| MonoGame runtime — *first visuals* | ⬜ |
| Bytecode compiler + VM with fibers | ⬜ |
| Hot reload | ⬜ |

## Try it

```bash
dotnet build
dotnet run --project src/Curtain.Cli -- tokens examples/01_spiral.curtain
dotnet run --project src/Curtain.Cli -- parse  examples/01_spiral.curtain
dotnet run --project src/Curtain.Cli -- check  examples/01_spiral.curtain
```

`parse` prints the syntax tree, which is the clearest way to see what the
compiler actually understood:

```
CompilationUnit (1 declarations)
└─ Pattern 'Spiral'
   └─ Block (2 statements)
      ├─ Var 'a'
      │  └─ Angle 0deg
      └─ Repeat
         ├─ Number 200
         └─ Block (3 statements)
            ├─ Fire <anonymous bullet>
            │  ├─ Property 'speed'
            │  │  └─ Number 120
            │  ├─ Property 'angle'
            │  │  └─ Identifier 'a'
            │  └─ Property 'color'
            │     └─ Color #ff4488
            ├─ Assign +=
            │  ├─ Identifier 'a'
            │  └─ Angle 13deg
            └─ Wait
               └─ Duration 0.05s
```

## Units are part of the grammar

Curtain has no bare "magic numbers" for the quantities that matter. Angles and
durations are **lexical literals** with units, normalised at the lexer boundary:

| You write | Token | Stored as |
|---|---|---|
| `120` | Number | `120` |
| `13deg` | Angle | `13` degrees |
| `1.57rad` | Angle | `89.95` degrees |
| `0.05s` | Duration | `0.05` seconds |
| `250ms` | Duration | `0.25` seconds |
| `#ff4488` | Color | rgb(255, 68, 136) |

Because radians are converted to degrees and milliseconds to seconds during lexing,
every later stage of the compiler can assume one canonical unit. An entire category
of bug is deleted before the parser has even run.

## Errors are part of the product

```
error[E0003]: unknown unit suffix 'parsecs'
  ┌─ examples/_broken.curtain:5:15
  │
5 │     var a = 13parsecs
  │               ^^^^^^^ 'parsecs' is not a known unit
  │
  = help: known units are 'deg' and 'rad' for angles, 's' and 'ms' for durations
```

The lexer never stops at the first mistake. It reports, recovers, and keeps going, so
one run shows you everything that's wrong rather than making you play whack-a-mole.

## Layout

```
src/
  Curtain.Core/       spans, diagnostics, tokens, lexer, parser, AST
  Curtain.Analysis/   symbol table, type checker
  Curtain.Backend/    tree-walking interpreter, then bytecode compiler + VM
  Curtain.Cli/        the `curtain` command
tests/
  Curtain.Tests/      xUnit suite
examples/             real patterns, used as integration tests
docs/                 language specification
```

## Licence

MIT.
