internal static class VisitAnalytics
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void ReportGameVisit(string gameEvent);
#endif

    internal static void TitleViewed() => Report("TITLE_VIEWED");
    internal static void FirstBlockPlaced() => Report("FIRST_BLOCK_PLACED");

    private static void Report(string gameEvent)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        ReportGameVisit(gameEvent);
#endif
    }
}
