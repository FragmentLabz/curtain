# Curtain cheat-sheet

Everything Curtain currently understands. Use this to write your own `.curtain` files.

> **Scope note.** `check` now runs the full front end — tokens, grammar *and* meaning.
> Undefined variables, misspelled properties and a number where an angle belongs are all
> caught. `compile` prints the bytecode the file turns into. `run` compiles it and
> executes it on the VM, printing what it fired; `run --html out.html` also writes a
> page that plays the whole thing back in a browser.

---

## Literals

| You write | Token kind | Stored as |
|---|---|---|
| `42`, `0.05` | Number | the number |
| `90deg` | Angle | `90` degrees |
| `1.5708rad` | Angle | `90` degrees — converted at lex time |
| `1s`, `0.05s` | Duration | seconds |
| `250ms` | Duration | `0.25` seconds — converted at lex time |
| `#f48` | Color | expands to `#ff4488` |
| `#ff4488` | Color | rgb |
| `#ff4488cc` | Color | rgba |
| `"text"` | String | escapes `\n \t \r \\ \"` resolved |
| `myVar`, `angle_to`, `_x` | Identifier | letters, digits, `_`; cannot start with a digit |

`13deg` is one token, not `13` followed by `deg`. Radians become degrees and
milliseconds become seconds during lexing, so nothing after that has to check which unit
a number is in.

## Keywords (21)

```
pattern   bullet    var       repeat    wait      fire
spread    over      from      parallel  on        spawn
despawn   turn      toward    if        else      it
player    true      false
```

A word that merely *starts* with a keyword is still an identifier — `firearm` is one name,
not `fire` + `arm`.

## Operators

```
arithmetic     +   -   *   /   %
assignment     =   +=  -=  *=  /=
comparison     ==  !=  <   <=  >   >=
logical        &&  ||  !
```

## Punctuation

```
( )   { }   [ ]   ,   :   .   ;
```

## Comments

```curtain
// to the end of the line

/* across
   several lines */
```

---

## Grammar

```
program     ::= declaration*
declaration ::= patternDecl | bulletDecl

patternDecl ::= 'pattern' NAME block
bulletDecl  ::= 'bullet' NAME '{' (property | onSpawn)* '}'
onSpawn     ::= 'on' 'spawn' block
property    ::= NAME ':' expr ','?

block       ::= '{' statement* '}'
statement   ::= 'var' NAME '=' expr
              | 'repeat' expr block
              | 'wait' expr
              | 'fire' ('bullet' | NAME) ('{' property* '}')?
              | 'spread' expr 'over' expr 'from' expr block
              | 'parallel' block
              | 'if' expr block ('else' block)?
              | 'turn' 'toward' expr ('over' expr)?
              | 'despawn'
              | lvalue ASSIGN_OP expr
              | call
```

Property separators are optional — commas or newlines both work.

## Error codes

Every one of these is covered by the test suite.

**Lexer**

| Code | Meaning | Trigger it with |
|---|---|---|
| `E0001` | unexpected character | `a & b` |
| `E0002` | unterminated string | `"never closed` |
| `E0003` | unknown unit suffix | `30furlongs` |
| `E0004` | malformed colour literal | `#gg44` |
| `E0005` | unterminated block comment | `/* forever` |
| `E0006` | malformed number | `1.2.3` |
| `W0001` | unknown escape sequence | `"a\q"` |

**Parser**

| Code | Meaning | Trigger it with |
|---|---|---|
| `E1001` | expected a specific token | `spread 7 from 0deg { }` |
| `E1002` | expected a declaration | `var x = 1` at top level |
| `E1003` | expected a property | `bullet B { 5 }` |
| `E1004` | `fire` needs a bullet target | `fire 5` |
| `E1005` | expected a statement | a stray `,` in a block |
| `E1006` | cannot assign to this | `1 + 2 = 3` |
| `E1007` | expression has no effect | `1 + 2` as a statement |
| `E1008` | expected an expression | `var x =` |

When a keyword is missing, the parser skips the expression it introduced rather than
reporting twice — a missing `over` gives you one error, not two.

**Analyser**

| Code | Meaning | Trigger it with |
|---|---|---|
| `E2001` | name not found in scope | `fire bullet { speed: nope }` |
| `E2002` | unknown bullet type | `fire Homng { }` |
| `E2003` | type mismatch | `fire bullet { angle: 120 }` |
| `E2004` | unknown property | `fire bullet { sped: 100 }` |
| `E2005` | declared more than once | two `var a` in one block |
| `E2006` | count is not a plain number | `repeat 3deg { }` |
| `E2007` | `it` outside a `spread` | `fire bullet { angle: it }` |
| `E2008` | unknown pattern | `Phase9()` |
| `E2009` | operator does not apply | `90deg * 90deg` |
| `E2010` | condition is not true/false | `if 90deg { }` |
| `W2011` | property set twice | `{ speed: 1, speed: 2 }` |
| `E2012` | wrong number of arguments | `random(1)` |

Neither the lexer nor the analyser stops at the first mistake. Both report the problem,
recover, and carry on, so one run shows you everything.

## Types

Six of them: `Number`, `Angle`, `Duration`, `Color`, `Bool`, `String`.

The rule that matters: **`Angle` and `Duration` are not `Number`.**

| Expression | Result |
|---|---|
| `Angle + Angle` | `Angle` |
| `Angle - Angle` | `Angle` |
| `Angle * Number` | `Angle` |
| `Angle / Number` | `Angle` |
| `Angle / Angle` | `Number` — the units cancel |
| `Angle + Number` | **error** |
| `Angle + Duration` | **error** |
| `Angle * Angle` | **error** |

Durations behave identically. Comparisons need both sides to be the same type, so
`if a > 5` is an error when `a` is an angle — write `if a > 5deg`.

Property types: `speed` `radius` `damage` are `Number`, `angle` is `Angle`,
`lifetime` is `Duration`, `color` is `Color`.

## Spreads

`spread 7 over 60deg from 90deg { ... }` fires 7 bullets centred on `90deg`, with the
first and last on the edges of the arc, so they are 10 degrees apart.

`over 360deg` makes an even ring instead: `spread 8 over 360deg` puts 8 bullets 45
degrees apart, with no two sharing a direction. With an odd count one bullet goes
exactly along `from`. With an even count `from` falls midway between two bullets.

## Built-in functions

| Call | Returns |
|---|---|
| `angle_to(player)` | `Angle` from the firing point to the player |
| `distance_to(player)` | `Number` of pixels |
| `random(low, high)` | `Number` between the two |
| `sin(angle)`, `cos(angle)` | `Number` |

Inside an `on spawn` block these are measured from the bullet. Everywhere else they are
measured from the boss.

---

## Writing your own file

Put a `.curtain` file anywhere and pass its path:

```bash
dotnet run --project src/Curtain.Cli -- check  path/to/yours.curtain
dotnet run --project src/Curtain.Cli -- tokens path/to/yours.curtain
dotnet run --project src/Curtain.Cli -- run    path/to/yours.curtain --seconds 5
dotnet run --project src/Curtain.Cli -- run    path/to/yours.curtain --html yours.html
dotnet run --project src/Curtain.Cli -- compile path/to/yours.curtain
```

`compile` prints the bytecode your pattern turned into, which is handy for checking the
compiler understood what you meant.

`run` takes `--pattern <name>` to pick which pattern to execute, `--seconds <n>` for how
long to run it, `--html <file>` to write a self-contained page that animates the result,
and `--backend tree` to run on the tree-walker instead of the bytecode VM. With no
`--pattern` it runs the last one in the file.

`examples/playground.curtain` is a scratch file set up for exactly this, with a block of
commented-out mistakes at the bottom you can uncomment one at a time.

The quickest way to get a feel for the language is to write something wrong on purpose
and see what the error says.
