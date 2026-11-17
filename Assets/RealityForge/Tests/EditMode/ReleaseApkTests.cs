using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Editor;
using RealityForge.UI;

namespace RealityForge.Tests.EditMode
{
    /// <summary>The release APK rules (S7-T06): not debuggable, no INTERNET, version and hash in Settings.</summary>
    public sealed class ReleaseApkTests
    {
        const string CleanBadging =
            "package: name='com.realityforge.ar' versionCode='1' versionName='1.0' platformBuildVersionName='15'\n" +
            "sdkVersion:'26'\n" +
            "uses-permission: name='android.permission.CAMERA'\n" +
            "application-label:'RealityForge AR'\n" +
            "launchable-activity: name='com.unity3d.player.UnityPlayerGameActivity'\n";

        [Test]
        public void ACleanReleaseApkHasNoProblems()
        {
            Assert.That(ReleaseApk.Problems(CleanBadging), Is.Empty);
        }

        [Test]
        public void ADebuggableApkFails()
        {
            var problems = ReleaseApk.Problems(CleanBadging + "application-debuggable\n");
            Assert.That(problems, Has.Count.EqualTo(1));
            StringAssert.Contains("debuggable", problems[0]);
        }

        [Test]
        public void AnApkAskingForInternetFails()
        {
            var problems = ReleaseApk.Problems(CleanBadging + "uses-permission: name='android.permission.INTERNET'\r\n");
            Assert.That(problems, Has.Count.EqualTo(1));
            StringAssert.Contains("INTERNET", problems[0]);
        }

        [Test]
        public void NetworkStateIsNotMistakenForInternet()
        {
            Assert.That(ReleaseApk.Problems(CleanBadging + "uses-permission: name='android.permission.ACCESS_NETWORK_STATE'\n"), Is.Empty);
        }

        [Test]
        public void EmptyOrBrokenAaptOutputFails()
        {
            Assert.That(ReleaseApk.Problems(""), Is.Not.Empty);
            Assert.That(ReleaseApk.Problems("ERROR: dump failed because no AndroidManifest.xml found"), Is.Not.Empty);
        }

        [Test]
        public void TheAppManifestGetsOneRemoveEntryForInternet()
        {
            const string launcher =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" android:installLocation=\"preferExternal\">\n" +
                "  <application android:label=\"@string/app_name\" />\n" +
                "</manifest>\n";

            var once = ReleaseApk.RemovePermission(launcher, ReleaseApk.InternetPermission);
            var twice = ReleaseApk.RemovePermission(once, ReleaseApk.InternetPermission);

            StringAssert.Contains("xmlns:tools=\"http://schemas.android.com/tools\"", once);
            StringAssert.Contains("android:name=\"android.permission.INTERNET\"", once);
            StringAssert.Contains("tools:node=\"remove\"", once);
            StringAssert.Contains("<application", once);
            StringAssert.Contains("encoding=\"utf-8\"", once);
            Assert.AreEqual(once, twice, "a second build must not add a second entry");
        }

        [Test]
        public void SettingsShowsVersionAndShortHash()
        {
            var build = new BuildMetadata { version = "1.0", gitCommit = "a1cd821f00d2c3b4e5f60718293a4b5c6d7e8f90" };
            Assert.AreEqual("Version 1.0  build a1cd821", SettingsView.VersionText(build));
            Assert.AreEqual(string.Empty, SettingsView.VersionText(null));
        }
    }
}
