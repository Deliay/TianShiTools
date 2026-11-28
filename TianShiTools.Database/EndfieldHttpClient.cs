namespace TianShiTools.Database;

public class EndfieldMessageHandler : HttpClientHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var retries = 0;

        while (retries++ < 3)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(7));
                return await base.SendAsync(request, cts.Token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Request {request.RequestUri} failed: {ex.Message}");
            }
        }
        throw new TimeoutException($"Retried {retries - 1} times for request: {request.RequestUri}");
    }
}
