# Shizuku instantiates this service outside the normal Android component lifecycle.
-keep class io.opensweep.android.CacheTrimService { *; }
-keep class io.opensweep.android.ICacheTrimService** { *; }
-keep class rikka.shizuku.** { *; }
