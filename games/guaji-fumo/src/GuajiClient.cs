using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace GameValueEditor.Modules.GuajiFumo;

internal sealed partial class GuajiClient
{
    internal static async Task<JsonElement> Send(Uri uri, string request, int id)
    {
        using var socket = new ClientWebSocket(); socket.Options.Proxy = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            await socket.ConnectAsync(uri, timeout.Token).ConfigureAwait(false);
            await socket.SendAsync(Encoding.UTF8.GetBytes(request), WebSocketMessageType.Text, true, timeout.Token).ConfigureAwait(false);
            for (var index = 0; index < 100; index++)
            {
                using var buffer = new MemoryStream(); var chunk = new byte[16384]; WebSocketReceiveResult received;
                do
                {
                    received = await socket.ReceiveAsync(new ArraySegment<byte>(chunk), timeout.Token).ConfigureAwait(false);
                    if (received.MessageType != WebSocketMessageType.Text) throw new InvalidOperationException("游戏接口连接提前结束。");
                    buffer.Write(chunk, 0, received.Count);
                    if (buffer.Length > 4 * 1024 * 1024) throw new InvalidOperationException("游戏接口回执过大。");
                } while (!received.EndOfMessage);
                using var message = JsonDocument.Parse(buffer.ToArray()); var root = message.RootElement;
                if (!root.TryGetProperty("id", out var responseId)) continue;
                if (responseId.GetInt32() != id || root.TryGetProperty("error", out _)) throw new InvalidOperationException("游戏接口回执无效。");
                var result = root.GetProperty("result");
                if (result.TryGetProperty("exceptionDetails", out _)) throw new InvalidOperationException("游戏接口执行未确认，不会自动重试。");
                return result.GetProperty("result").GetProperty("value").Clone();
            }
            throw new InvalidOperationException("游戏接口未返回结果，不会自动重试。");
        }
        finally
        {
            if (socket.State == WebSocketState.Open)
            {
                using var close = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "finished", close.Token).ConfigureAwait(false); }
                catch (Exception error) when (error is WebSocketException or OperationCanceledException) { socket.Abort(); }
            }
        }
    }
}
