using System.Text.Json;
using System.Threading.Tasks;

namespace LauncherKit.Core.Bridge
{
    public interface IBridgeMethodHandler<in TContext>
    {
        bool CanHandle(string method);
        Task<object> HandleAsync(string method, JsonElement? args, TContext ctx);
    }
}
