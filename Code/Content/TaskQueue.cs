using System;
using System.Threading.Tasks;

// does things one after another, in the order they were asked for
public sealed class TaskQueue
{
	private Task last = Task.CompletedTask;

	// returns what the task gives, starting it once those before it are done
	public async Task<T> Run<T>( Func<Task<T>> get )
	{
		var before = last;
		var done = new TaskCompletionSource();
		last = done.Task;

		try
		{
			await before;
			return await get();
		}
		finally
		{
			done.SetResult();
		}
	}
}
