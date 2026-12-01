using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Keeb.App;

[Activity(Name = "com.graphicmismatch.keeb.MainActivity", Exported = true, Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    const int PickFolderRequest = 4701;
    static TaskCompletionSource<Android.Net.Uri?>? picking;

    /// <summary>Android's folder picker (ACTION_OPEN_DOCUMENT_TREE): the folder the user chose, or null if they backed out.</summary>
    public static Task<Android.Net.Uri?> PickFolder()
    {
        picking?.TrySetResult(null);
        picking = new();
        var intent = new Android.Content.Intent(Android.Content.Intent.ActionOpenDocumentTree);
        intent.AddFlags(Android.Content.ActivityFlags.GrantReadUriPermission | Android.Content.ActivityFlags.GrantPersistableUriPermission);
        Platform.CurrentActivity!.StartActivityForResult(intent, PickFolderRequest);
        return picking.Task;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Android.Content.Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickFolderRequest) return;
        picking?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
        picking = null;
    }
}
