using Xunit;

// A test here that waits holds a worker of the process's pool while it does, and the links under test dial, read, open and time
// their answers on that same pool. Run beside each other, enough waiting tests leave the work they wait for no worker to run on,
// and on a busy machine the pool adds one only after seconds. One test at a time: what a test waits for is its own link's work.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
