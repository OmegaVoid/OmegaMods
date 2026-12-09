# AGENTS.md

Instructions for AI agents working in this repository. OmegaMods contains mods for the game
[Vintage Story](https://www.vintagestory.at): `BackpackOverhaul` and `Thaumaturgy`.

## Vintage Story modding references

- **Modding guide (wiki):** https://wiki.vintagestory.at/Modding:Using_The_Modding_Wiki
- **Official API documentation:** https://apidocs.vintagestory.at

Consult these before relying on assumptions about the game API, asset formats or mod structure.

## `GAME_PATH` — compiled game libraries

`GAME_PATH` is the reference to the compiled Vintage Story game libraries (the game's `.dll`
assemblies), not to source code. Use it to look up what the base game exposes (types, members,
behaviors, patch targets), for example by inspecting or decompiling the assemblies. Write any
decompiler output outside `GAME_PATH`.

- `GAME_PATH` is an **environment variable**. Its value is user specific and is **not** stored in
  this repository. Every user must assign it on their own machine.
- Never write the resolved value of `GAME_PATH` into a tracked file. Always refer to it by name.
- If `GAME_PATH` is not set or does not point to an existing directory, stop and ask the user to
  set it. Do not guess a location.

Setting it (once per machine):

```powershell
[Environment]::SetEnvironmentVariable("GAME_PATH", "<path to compiled game libraries>", "User")
```

```sh
export GAME_PATH="<path to compiled game libraries>"
```

### `GAME_PATH` is read-only

**An agent must NEVER modify anything at the `GAME_PATH` location.** This is absolute:

- Do not create, edit, rename, move or delete any file or directory under `GAME_PATH`.
- Do not run commands that write there (formatters, build output, code generation, `git` operations,
  package restores, decompilers with in-place output).
- Reading and searching are the only permitted operations.

If a task appears to require a change to the game libraries, implement it inside this repository
instead (for example as a mod class, a JSON patch or a Harmony patch) or ask the user.
