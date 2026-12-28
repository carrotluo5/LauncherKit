using System.Threading.Tasks;
using LauncherKit.Core.WebView;
using Xunit;

namespace LauncherKit.Core.Tests
{
    public sealed class WebViewPolicyTests
    {
        [Fact]
        public void GhostWindowPolicy_PatchesOnlyTransparentHelperWindowsAndRestores()
        {
            var ghostStyle = WebViewGhostWindowPolicy.WsExLayered
                | WebViewGhostWindowPolicy.WsExToolWindow
                | WebViewGhostWindowPolicy.WsExNoActivate;

            Assert.True(WebViewGhostWindowPolicy.IsTransparentGhostWindow(
                WebViewGhostWindowPolicy.TargetClassName, true, ghostStyle, true, 0, WebViewGhostWindowPolicy.LwaAlpha));
            Assert.False(WebViewGhostWindowPolicy.IsTransparentGhostWindow(
                "OtherClass", true, ghostStyle, true, 0, WebViewGhostWindowPolicy.LwaAlpha));
            Assert.False(WebViewGhostWindowPolicy.IsTransparentGhostWindow(
                WebViewGhostWindowPolicy.TargetClassName, false, ghostStyle, true, 0, WebViewGhostWindowPolicy.LwaAlpha));
            Assert.False(WebViewGhostWindowPolicy.IsTransparentGhostWindow(
                WebViewGhostWindowPolicy.TargetClassName, true, ghostStyle, true, 255, WebViewGhostWindowPolicy.LwaAlpha));

            var patch = WebViewGhostWindowPolicy.EvaluateExStyleUpdate(
                WebViewGhostWindowPolicy.TargetClassName, true, ghostStyle, true, 0, WebViewGhostWindowPolicy.LwaAlpha, false);
            Assert.True(patch.ShouldUpdate);
            Assert.True((patch.NewExStyle & WebViewGhostWindowPolicy.WsExTransparent) != 0);
            Assert.True(patch.TrackAsPatched);

            var alreadyPatched = WebViewGhostWindowPolicy.EvaluateExStyleUpdate(
                WebViewGhostWindowPolicy.TargetClassName, true, patch.NewExStyle, true, 0, WebViewGhostWindowPolicy.LwaAlpha, true);
            Assert.False(alreadyPatched.ShouldUpdate);
            Assert.True(alreadyPatched.TrackAsPatched);

            var restored = WebViewGhostWindowPolicy.EvaluateExStyleUpdate(
                WebViewGhostWindowPolicy.TargetClassName, true, patch.NewExStyle, true, 255, WebViewGhostWindowPolicy.LwaAlpha, true);
            Assert.True(restored.ShouldUpdate);
            Assert.True((restored.NewExStyle & WebViewGhostWindowPolicy.WsExTransparent) == 0);
            Assert.False(restored.TrackAsPatched);
        }

        [Fact]
        public async Task ResourcePolicy_SuspendsOnlyWhenHiddenOrMinimizedWithLowResourceAndRunningGame()
        {
            using var policy = new WebViewResourcePolicy();
            var suspendCount = 0;
            var resumeCount = 0;

            await policy.ApplyAsync(false, true, false, true, () => { suspendCount++; return Task.FromResult(true); }, () => resumeCount++);
            Assert.False(policy.ShouldSuspend);
            Assert.Equal(0, suspendCount);

            await policy.ApplyAsync(false, true, true, false, () => { suspendCount++; return Task.FromResult(true); }, () => resumeCount++);
            Assert.False(policy.ShouldSuspend);
            Assert.Equal(0, suspendCount);

            await policy.ApplyAsync(false, true, true, true, () => { suspendCount++; return Task.FromResult(true); }, () => resumeCount++);
            Assert.True(policy.ShouldSuspend);
            Assert.Equal(1, suspendCount);

            await policy.ApplyAsync(false, false, true, true, () => { suspendCount++; return Task.FromResult(true); }, () => resumeCount++);
            Assert.False(policy.ShouldSuspend);
            Assert.Equal(1, resumeCount);

            await policy.ApplyAsync(true, false, false, false, () => { suspendCount++; return Task.FromResult(true); }, () => resumeCount++);
            Assert.True(policy.ShouldSuspend);
            Assert.Equal(2, suspendCount);

            // Race condition: window restored while suspend task is in flight.
            var tcs = new TaskCompletionSource<bool>();
            var pendingApply = policy.ApplyAsync(false, false, false, false, () => tcs.Task, () => resumeCount++);
            Assert.False(policy.ShouldSuspend);
            await pendingApply;
            Assert.Equal(2, resumeCount);
        }

        [Fact]
        public async Task ResourcePolicy_ResumesIfRestoreOccursDuringInFlightSuspend()
        {
            using var policy = new WebViewResourcePolicy();
            var tcs = new TaskCompletionSource<bool>();
            var resumed = 0;

            var suspendTask = policy.ApplyAsync(true, false, false, false, () => tcs.Task, () => resumed++);
            Assert.True(policy.ShouldSuspend);

            await policy.ApplyAsync(false, false, false, false, () => Task.FromResult(true), () => resumed++);
            Assert.False(policy.ShouldSuspend);
            Assert.Equal(1, resumed);

            tcs.SetResult(true);
            await suspendTask;
            Assert.Equal(2, resumed);
        }
    }
}
