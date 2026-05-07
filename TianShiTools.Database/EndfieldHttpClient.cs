namespace TianShiTools.Database;

internal class EndfieldMessageHandler : HttpClientHandler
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
            catch (Exception ex)
            {
                Console.WriteLine($"Request {request.RequestUri} failed: " + ex.Message + ex.StackTrace);
            }
        }
        throw new TimeoutException($"Retired {retries} times for request: {request.RequestUri}");
    }
}
