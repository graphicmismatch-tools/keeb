using Microsoft.Extensions.DependencyInjection;

namespace Keeb.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new NavigationPage(new MainPage()));
		// MAUI crashes (ObjectDisposedException in MapIsFocused) if a focused Entry loses focus during
		// activity teardown, e.g. pressing Back while typing in the test field. Drop focus while we still can.
#if ANDROID
		window.Stopped += (_, _) => (Platform.CurrentActivity?.CurrentFocus)?.ClearFocus();
#endif
		return window;
	}
}