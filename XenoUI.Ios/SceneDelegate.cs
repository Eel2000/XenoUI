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
            if (scene is UIWindowScene windowScene)
            {
                Window ??= new UIWindow(windowScene);
                
                // Create our XenoView
                _xenoView = new XenoView();
                
                Window.RootViewController = _xenoView;
                Window.MakeKeyAndVisible();
            }
        }

        [Export("sceneDidDisconnect:")]
        public void DidDisconnect(UIScene scene) { }

        [Export("sceneDidBecomeActive:")]
        public void DidBecomeActive(UIScene scene)
        {
            _xenoView?.Engine?.EventDispatcher?.PostAsync(new Core.Events.LifecycleEvent(Core.Events.LifecycleState.Activated));
        }

        [Export("sceneWillResignActive:")]
        public void WillResignActive(UIScene scene)
        {
            _xenoView?.Engine?.EventDispatcher?.PostAsync(new Core.Events.LifecycleEvent(Core.Events.LifecycleState.Deactivated));
        }

        [Export("sceneWillEnterForeground:")]
        public void WillEnterForeground(UIScene scene)
        {
            _xenoView?.Engine?.EventDispatcher?.PostAsync(new Core.Events.LifecycleEvent(Core.Events.LifecycleState.Started));
        }

        [Export("sceneDidEnterBackground:")]
        public void DidEnterBackground(UIScene scene)
        {
            _xenoView?.Engine?.EventDispatcher?.PostAsync(new Core.Events.LifecycleEvent(Core.Events.LifecycleState.Backgrounded));
        }
    }
}
