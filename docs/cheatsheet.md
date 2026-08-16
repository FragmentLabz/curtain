# Curtain cheat-sheet

Everything the lexer currently understands. Use this to write your own `.curtain` files.

> **Scope note.** Only the lexer exists so far, so `check` verifies that every piece of
> text is a *legal token*. It does not yet verify that the code is *structurally sensible* —
> `pattern { { { fire fire` passes today. Grammar checking arrives with the parser.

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

Units are the point. `13deg` is **one** token, not `13` followed by `deg`. Radians become
degrees and milliseconds become seconds before the parser ever runs, so nothing downstream
has to ask which unit it's holding.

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

## Error codes

Every one of these is verified by the test suite.

| Code | Meaning | Trigger it with |
|---|---|---|
| `E0001` | unexpected character | `a & b` |
| `E0002` | unterminated string | `"never closed` |
| `E0003` | unknown unit suffix | `30furlongs` |
| `E0004` | malformed colour literal | `#gg44` |
| `E0005` | unterminated block comment | `/* forever` |
| `E0006` | malformed number | `1.2.3` |
| `W0001` | unknown escape sequence | `"a\q"` |

The lexer never stops at the first mistake. It reports, recovers with a best-guess token,
and carries on — so one run shows you everything.

---

## Writing your own file

Put a `.curtain` file anywhere and pass its path:

```bash
dotnet run --project src/Curtain.Cli -- check  path/to/yours.curtain
dotnet run --project src/Curtain.Cli -- tokens path/to/yours.curtain
```

`examples/playground.curtain` is a scratch file set up for exactly this, with a block of
commented-out mistakes at the bottom you can uncomment one at a time.

The fastest way to get a feel for the language is to **write something wrong on purpose**
and read what comes back. If a message reads badly to you, it'll read badly to a judge —
and error quality is a scoring line worth banking early.
