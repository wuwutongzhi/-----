namespace WWWeb
{
    /// <summary>
    /// Optional host integration bridge for evaluating page/news visibility conditions
    /// and emitting signals when pages are visited (zero dependency on game business logic).
    /// </summary>
    public interface IWebExternalContext
    {
        bool IsConditionMet(string conditionKey, string expectedValue);
        void OnSignal(string signalKey, string payload, WebNavigationEntry entry);
    }
}
