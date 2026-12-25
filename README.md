# Curtain

A small programming language for writing bullet-hell attack patterns.

*Danmaku* (弾幕) means "bullet curtain", which is where the name comes from.

Made for [Syntax Summit 2026](https://syntax-summit.devpost.com/).

## What it's for

Bullet patterns are annoying to write in a normal language. The maths isn't
hard, but the control flow is: each bullet is its own little script that has to
pause in the middle (fire, wait 200ms, turn towards the player, fire again),
and hundreds of them run at the same time.

In C# that means a coroutine or a state machine per bullet, and the pattern you
were trying to write gets buried in all of it.

In Curtain you just write the pattern:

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

That's the whole spiral.

## How it works

```
source -> lexer -> tokens -> parser -> AST -> analyser -> bytecode -> VM
```

All five stages are real. The lexer and parser are hand-written (recursive
descent, with a Pratt parser for expressions), the analyser does the type
checking, and the compiler turns the tree into bytecode that a small virtual
machine runs.

`wait` is the reason it's built this way. To pause a script halfway through and
carry on next frame, you need to be able to put the script down and pick it up
again. In the VM a paused script is just an instruction pointer, a locals array
and a small stack, so that's cheap. Every bullet gets one of these, called a
**fiber**.

There are two backends:

| | |
|---|---|
| tree-walker | walks the AST directly. Slower, but simple. |
| bytecode VM | about 1.4x faster. The default. |

They both implement `IBackend`, and the tests check that they produce exactly
the same bullets. Use `--backend tree` to switch.

## Status

| Stage | Done? |
|---|---|
| Spans and diagnostics | yes |
| Lexer | yes |
| Parser | yes |
| Type checker | yes |
| Tree-walking backend | yes |
| HTML player | yes |
| Bytecode compiler + VM | yes |
| MonoGame runtime | yes |
| Hot reload | not yet |

168 tests passing.

## Try it

```bash
dotnet build
dotnet test

dotnet run --project src/Curtain.Cli -- tokens  examples/01_spiral.curtain
dotnet run --project src/Curtain.Cli -- parse   examples/01_spiral.curtain
dotnet run --project src/Curtain.Cli -- check   examples/01_spiral.curtain
dotnet run --project src/Curtain.Cli -- compile examples/01_spiral.curtain
dotnet run --project src/Curtain.Cli -- run     examples/03_boss.curtain --seconds 45
```

To watch it in a window instead, there is a MonoGame runtime that steps the VM
one frame per draw:

```bash
dotnet run --project src/Curtain.Game -- examples/03_boss.curtain
```

Arrow keys (or WASD) move the player, so `angle_to(player)` aims at where you
actually are; `R` restarts the pattern and `Escape` quits. Until you press a
key the player sweeps side to side on its own.

Add `--html boss.html` to `run` and you get a single HTML file you can open in
a browser to watch the pattern play back, with the source next to it:

![the boss fight at 25 seconds](docs/boss-peak.png)

The whole 40-second boss fight is about 147 KB. The file only stores the
moments where a bullet changes direction — in between it travels in a straight
line, so the page works out where it is with a bit of trigonometry instead of
storing every frame.

## Units

Angles and durations are written with units, and the lexer turns them into one
standard unit straight away:

| You write | Type | Stored as |
|---|---|---|
| `120` | Number | 120 |
| `13deg` | Angle | 13 degrees |
| `1.57rad` | Angle | 89.95 degrees |
| `0.05s` | Duration | 0.05 seconds |
| `250ms` | Duration | 0.25 seconds |
| `#ff4488` | Color | rgb(255, 68, 136) |

So nothing after the lexer has to ask whether a number was in radians or
degrees.

## Units are types too

`Angle` and `Duration` are separate types from `Number`. That means forgetting
a unit is a compile error instead of a bullet that flies the wrong way:

```
error[E2003]: expected an angle, found a number
   ┌─ examples/03_boss.curtain:7:30
   │
 7 │         fire bullet { angle: 120 }
   │                              ^^^ this is a plain number
   │
   = help: did you mean '120deg'?
```

The rules:

| Expression | Result |
|---|---|
| `Angle + Angle` | `Angle` |
| `Angle * Number` | `Angle` |
| `Angle / Angle` | `Number` (units cancel) |
| `Angle + Number` | error |
| `Angle + Duration` | error |
| `Angle * Angle` | error |

The checker also catches undefined variables, unknown bullet types, misspelled
property names (with a "did you mean 'speed'?"), duplicate declarations,
non-number `repeat` counts, `it` used outside a `spread`, and calls to patterns
that don't exist.

Neither the lexer nor the analyser stops at the first mistake, so one run shows
you everything that's wrong.

## The bytecode

`curtain compile` prints it. The spiral above comes out as 27 instructions:

```
chunk 0  pattern Spiral   (3 locals)
     0  PushConst        0    ; 0deg
     1  StoreLocal       0
     2  PushConst        1    ; 200
     3  ToCount
     4  StoreLocal       1
     5  PushConst        2    ; 0
     6  StoreLocal       2
     7  LoadLocal        2
     8  LoadLocal        1
     9  Less
    10  JumpIfFalse      26   ; -> 26
    11  PushConst        3    ; 120
    12  LoadLocal        0
    13  PushConst        4    ; #ff4488
    14  Fire             0    ; bullet { speed, angle, color }
    15  LoadLocal        0
    16  PushConst        5    ; 13deg
    17  Add
    18  StoreLocal       0
    19  PushConst        6    ; 0.05s
    20  Wait
    21  LoadLocal        2
    22  PushConst        7    ; 1
    23  Add
    24  StoreLocal       2
    25  Jump             7    ; -> 7
    26  Return
```

Most of it is normal stack-machine stuff. The ones specific to Curtain are
`Wait`, `Fire`, `SpreadAngle`, `Turn`, `SpawnFiber` and `AwaitFibers`, which is
why patterns compile down so small.

Variable names are turned into slot numbers at compile time, so at runtime a
variable is just an array index.

## Speed

`examples/03_boss.curtain` is a three-phase boss fight. Running it to the end:

```
bullets fired    1512
peak on screen   633
frames simulated 2415
game time        40.25s
real time        45ms
```

## Layout

```
src/
  Curtain.Core/       spans, diagnostics, tokens, lexer, parser, AST
  Curtain.Analysis/   scopes, symbols, types, the checks
  Curtain.Backend/    tree-walker, bytecode compiler, VM
  Curtain.Cli/        the `curtain` command
  Curtain.Game/       the MonoGame window
tests/
  Curtain.Tests/      xUnit tests
examples/             example patterns, also used as tests
docs/                 cheat sheet
```

## Licence

MIT. See [LICENSE](LICENSE).
