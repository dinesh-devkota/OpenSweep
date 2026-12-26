package io.opensweep.android;

import org.junit.Test;

import static org.junit.Assert.assertSame;

public class AppLanguageTest {
    @Test public void storedPreferenceUsesStableLanguageTags() {
        assertSame(AppLanguage.ENGLISH, AppLanguage.fromTag("en"));
        assertSame(AppLanguage.SIMPLIFIED_CHINESE, AppLanguage.fromTag("zh-CN"));
        assertSame(AppLanguage.TRADITIONAL_CHINESE, AppLanguage.fromTag("zh-TW"));
        for (AppLanguage choice : AppLanguage.values()) assertSame(choice, AppLanguage.fromTag(choice.tag));
    }

    @Test public void missingOrUnknownLanguageFollowsSystem() {
        assertSame(AppLanguage.SYSTEM, AppLanguage.fromTag(null));
        assertSame(AppLanguage.SYSTEM, AppLanguage.fromTag(""));
        assertSame(AppLanguage.SYSTEM, AppLanguage.fromTag("unknown"));
    }
}
