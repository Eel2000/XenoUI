using XenoUI.Ios.Xeno;

namespace XenoUI.Ios
{
    [Register("SceneDelegate")]
    public class SceneDelegate : UIResponder, IUIWindowSceneDelegate
    {
        private XenoView? _xenoView;

        [Export("window")]
        public UIWindow? Window { get; set; }

        [Export("scene:willConnectToSession:options:")]
        public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
        {
            // Use this method to optionally configure and attach the UIWindow 'Window' to the provided UIWindowScene 'scene'.
            // Since we are not using a storyboard, the 'Window' property needs to be initialized and attached to the scene.
            // This delegate does not imply the connecting scene or session are new (see UIApplicationDelegate 'GetConfiguration' instead).
            if (scene is UIWindowScene windowScene)
            {
                Window ??= new UIWindow(windowScene);
                
                // Create our XenoView
                var xv = new XenoView();
                _xenoView = xv;
                // xv.View.Frame = Window.Frame;
                // xv.View.AutoresizingMask = UIViewAutoresizing.All;
                
                
                Window.RootViewController = xv;
                Window.MakeKeyAndVisible();
            }
        }

        [Export("sceneDidDisconnect:")]
        public void DidDisconnect(UIScene scene)
        {
            // Called as the scene is being released by the system.
            // This occurs shortly after the scene enters the background, or when its session is discarded.
            // Release any resources associated with this scene that can be re-created the next time the scene connects.
            // The scene may re-connect later, as its session was not neccessarily discarded (see UIApplicationDelegate `DidDiscardSceneSessions` instead).
            // A reconnection creates a new XenoView (WillConnect): release this
            // one, otherwise its engine (native slabs, timers) leaks.
            if (Window != null) Window.RootViewController = null;
            _xenoView?.Dispose();
            _xenoView = null;
            Window = null;
        }

        [Export("sceneDidBecomeActive:")]
        public void DidBecomeActive(UIScene scene)
        {
            _xenoView?.HandleForeground();
        }

        [Export("sceneWillResignActive:")]
        public void WillResignActive(UIScene scene)
        {
            // Also fires for Control Center, calls and the app switcher while the
            // app is still visible: backgrounding waits for DidEnterBackground.
        }

        [Export("sceneWillEnterForeground:")]
        public void WillEnterForeground(UIScene scene)
        {
            // Called as the scene transitions from the background to the foreground.
            // Use this method to undo the changes made on entering the background.
        }

        [Export("sceneDidEnterBackground:")]
        public void DidEnterBackground(UIScene scene)
        {
            // Called as the scene transitions from the foreground to the background.
            // Use this method to save data, release shared resources, and store enough scene-specific state information
            // to restore the scene back to its current state.
            _xenoView?.HandleBackground();
        }
    }
}
