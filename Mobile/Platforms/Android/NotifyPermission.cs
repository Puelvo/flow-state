using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using Microsoft.Maui.Storage;

namespace FlowState.Mobile;

/// <summary>
/// Android 13+ bildirim izni. Doğrudan Android'den istenir (MAUI'nin izin katmanı bu cihazlarda soruyu hiç göstermeden
/// sessizce düşebiliyordu). İki kez reddedilince sistem bir daha sormaz; o zaman yalnızca ayarlara yönlendirilir.
/// </summary>
public static class NotifyPermission
{
	public const int RequestCode = 4711;
	const string AskedKey = "notifAsked";

	public static bool Granted =>
		!OperatingSystem.IsAndroidVersionAtLeast(33) ||
		ContextCompat.CheckSelfPermission(Android.App.Application.Context, Manifest.Permission.PostNotifications) == Permission.Granted;

	/// <summary>Sistem sorusunu gösterir. Zaten izin varsa ya da sistem artık sormuyorsa bir şey yapmaz.</summary>
	public static void Request(Activity a)
	{
		if (Granted || Blocked(a)) return;
		Preferences.Set(AskedKey, true);
		ActivityCompat.RequestPermissions(a, new[] { Manifest.Permission.PostNotifications }, RequestCode);
	}

	/// <summary>Daha önce soruldu ve sistem artık soru göstermiyor (iki kez reddedildi ya da ayarlardan kapatıldı).</summary>
	public static bool Blocked(Activity a) =>
		!Granted && Preferences.Get(AskedKey, false) && !ActivityCompat.ShouldShowRequestPermissionRationale(a, Manifest.Permission.PostNotifications);

	/// <summary>Uygulamanın bildirim ayarları sayfası.</summary>
	public static void OpenSettings(Activity a)
	{
		try
		{
			var i = new Intent(Android.Provider.Settings.ActionAppNotificationSettings)
				.PutExtra(Android.Provider.Settings.ExtraAppPackage, a.PackageName);
			a.StartActivity(i);
		}
		catch { }
	}
}
