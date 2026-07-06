namespace XenoUI.Android
{
    [Activity(Label = "@string/app_name", MainLauncher = true, Theme = "@android:style/Theme.NoTitleBar.Fullscreen")]
    public class MainActivity : Activity
    {
        private Xeno.XenoView _xenoView;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            _xenoView = new Xeno.XenoView(this);
            SetContentView(_xenoView);
        }

        public override async void OnBackPressed()
        {
            if (_xenoView?.Engine?.EventDispatcher != null)
            {
                // Post the back event to the XenoUI EventDispatcher asynchronously
                var evt = new XenoUI.Core.Events.BackRequestedEvent();
                bool consumed = await _xenoView.Engine.EventDispatcher.PostAsync(evt);

                // If XenoUI didn't consume the event (e.g., at root page), let the OS handle it
                if (!consumed)
                {
                    base.OnBackPressed();
                }
            }
            else
            {
                base.OnBackPressed();
            }
        }
    }
}