package io.opensweep.android;

import android.content.Context;
import android.content.res.Configuration;

import java.util.Locale;

/** The saved tag is independent of the order and translated names of the choices. */
enum AppLanguage {
    SYSTEM("system", R.string.language_system),
    ENGLISH("en", R.string.language_english),
    SIMPLIFIED_CHINESE("zh-CN", R.string.language_simplified_chinese),
    TRADITIONAL_CHINESE("zh-TW", R.string.language_traditional_chinese),
    JAPANESE("ja", R.string.language_japanese),
    KOREAN("ko", R.string.language_korean),
    SPANISH("es", R.string.language_spanish),
    FRENCH("fr", R.string.language_french),
    GERMAN("de", R.string.language_german),
    PORTUGUESE("pt-BR", R.string.language_portuguese),
    RUSSIAN("ru", R.string.language_russian),
    ITALIAN("it", R.string.language_italian),
    ARABIC("ar", R.string.language_arabic),
    HINDI("hi", R.string.language_hindi),
    INDONESIAN("id", R.string.language_indonesian);

    private static final String PREFERENCES = "appearance";
    private static final String KEY = "language";
    final String tag;
    final int label;

    AppLanguage(String tag, int label) {
        this.tag = tag;
        this.label = label;
    }

    static AppLanguage fromTag(String tag) {
        for (AppLanguage language : values()) {
            if (language.tag.equals(tag)) return language;
        }
        return SYSTEM;
    }

    static AppLanguage current(Context context) {
        return fromTag(context.getSharedPreferences(PREFERENCES, Context.MODE_PRIVATE)
                .getString(KEY, SYSTEM.tag));
    }

    void save(Context context) {
        context.getSharedPreferences(PREFERENCES, Context.MODE_PRIVATE).edit().putString(KEY, tag).apply();
    }

    // Use an unmodified activity or service base so "Follow system" tracks future locale changes.
    Context applyTo(Context base) {
        if (this == SYSTEM) return base;
        Configuration override = new Configuration();
        override.setLocale(Locale.forLanguageTag(tag));
        return base.createConfigurationContext(override);
    }
}
