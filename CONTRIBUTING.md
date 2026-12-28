# Contributing to ORE

A larger idea should begin as an issue, so that it can be agreed on before you build it. The main rules of the design are in [AGENTS.md](AGENTS.md), for people as well as for coding agents.

## Set up

After cloning, turn on the git hooks:

```sh
git config core.hooksPath .githooks
```

Every commit needs a [Developer Certificate of Origin](https://developercertificate.org/) sign-off, which `git commit -s` adds. The hooks refuse a commit without it.

What you send for `examples/DemoGame` is under [0BSD](examples/DemoGame/LICENSE), free to use without conditions; the add-on that it links and the rest of ORE stay under the [MPL 2.0](LICENSE).

## Check your work

While you work, run `tools/check.sh`, or `tools/check.sh <test project>...`. It builds, runs the tests of the structure and of what changed, and checks the format.

On a pull request, GitHub runs the tests and checks the format and the hooks. It leaves out `NoPartOfAStepAllocatesOnceWarm`, which plays fights and holds each to a budget. A fight goes another way on another processor, so on your machine it can miss a budget without a fault of yours. A maintainer runs it before a merge.

The tests in `tests/Ore.Godot.Tests` run inside Godot 4.8 .NET. Run them after a change of the host:

```sh
dotnet build
timeout 400 godot --headless --path tests/Ore.Godot.Tests
```

## Send a change

Work on a short-lived branch and open a pull request against `main`, with one change in each. If somebody who uses ORE would notice the change, add a line under "Unreleased" in [CHANGELOG.md](CHANGELOG.md), with what breaks first.

## AI tools

You may use AI tools, as long as you have read, understood and tested what you send.
