namespace Curtain.Backend;

// The seam between the language and how it is executed. Two implementations
// sit behind it: the tree-walker and the bytecode VM. The tests run the same
// pattern through both and check the bullets match.
public interface IBackend
{
    // "tree-walker" or "bytecode VM", for the CLI to print.
    string Name { get; }

    World World { get; }

    RunResult Run(string patternName, double seconds, bool recordTracks);
}
