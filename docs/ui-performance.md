# UI performance measurements

Set `HEALTHCLIQUE_UI_PERF=1` in the environment before starting the app with
`devrunners/fastreload.bat`. Measurements are written asynchronously to
`ui-performance.log` in the HealthClique local app data directory on Windows,
or MAUI's app data directory on other platforms, and to the debug output.
The instrumentation is off by default.

Each route entry records construction time, the first observed loaded and
nonzero-size events, and the next dispatcher callback. It also records root
layout count and elapsed time, style applications, and grid reflows over
the following 700 ms. A value of -1 means the event was not observed.
These event timings are rendering indicators. They do not measure the
compositor's actual first presented frame.

Compare first visits and repeat visits on the same device. Also test window
resizing, role changes, back navigation, the smoke screen, and Home and Store.
For actual frame presentation and platform rendering costs, capture a platform
UI trace alongside these logs.
