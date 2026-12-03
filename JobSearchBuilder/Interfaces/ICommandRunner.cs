using JobSearchBuilder.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JobSearchBuilder.Interfaces
{
    /// <summary>
    /// Runs an external command with a list of arguments. Each argument is passed as one
    /// argv entry; implementations must not route arguments through a shell.
    /// </summary>
    public interface ICommandRunner
    {
        Task<CommandResult> RunAsync(IList<string> arguments, int timeoutMilliseconds);
    }
}
