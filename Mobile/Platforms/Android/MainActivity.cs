using Android.App;
using Android.Content.PM;
using Android.OS;

namespace FlowState.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	bool hadPermission;

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);
		hadPermission = NotifyPermission.Granted;
		NotifyPermission.Request(this); // ilk açılışta bir kez sorulur
	}

	public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
	{
		base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
		if (requestCode == NotifyPermission.RequestCode) PermissionMaybeChanged();
	}

	// Ayarlardan izin verilip geri dönülünce de süren oturumun bildirimi hemen çıksın.
	protected override void OnResume()
	{
		base.OnResume();
		PermissionMaybeChanged();
	}

	void PermissionMaybeChanged()
	{
		bool now = NotifyPermission.Granted;
		if (now && !hadPermission) MainPage.Current?.NotificationsAllowed();
		hadPermission = now;
	}
}
