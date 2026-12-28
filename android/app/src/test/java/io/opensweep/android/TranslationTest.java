package io.opensweep.android;

import org.junit.Test;
import org.w3c.dom.Element;
import org.w3c.dom.Node;
import org.w3c.dom.NodeList;

import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import javax.xml.parsers.DocumentBuilder;
import javax.xml.parsers.DocumentBuilderFactory;

import static org.junit.Assert.*;

public class TranslationTest {
    private static final Pattern ARGUMENT = Pattern.compile("%(?:\\d+\\$)?[a-zA-Z]");

    @Test public void translationsCoverEnglishStringsAndPreserveFormatArguments() throws Exception {
        Map<String, List<String>> english = stringsIn("values");
        assertFalse(english.isEmpty());
        for (AppLanguage choice : AppLanguage.values()) {
            if (choice == AppLanguage.SYSTEM || choice == AppLanguage.ENGLISH) continue;
            String qualifier;
            switch (choice) {
                case TRADITIONAL_CHINESE: qualifier = "b+zh+Hant"; break;
                case INDONESIAN: qualifier = "in"; break;
                default: qualifier = choice.tag.split("-")[0];
            }
            Map<String, List<String>> translated = stringsIn("values-" + qualifier);
            assertEquals(choice.tag, english.keySet(), translated.keySet());
            for (String key : english.keySet())
                assertEquals(choice.tag + " " + key, english.get(key), translated.get(key));
        }
    }

    private static Map<String, List<String>> stringsIn(String directory) throws Exception {
        File[] files = new File("src/main/res", directory).listFiles((dir, name) -> name.endsWith(".xml"));
        assertNotNull(directory, files);
        DocumentBuilder builder = DocumentBuilderFactory.newInstance().newDocumentBuilder();
        Map<String, List<String>> result = new TreeMap<>();
        for (File file : files) {
            NodeList resources = builder.parse(file).getDocumentElement().getChildNodes();
            for (int i = 0; i < resources.getLength(); i++) {
                Node node = resources.item(i);
                if (!(node instanceof Element)) continue;
                Element resource = (Element) node;
                if ("false".equals(resource.getAttribute("translatable"))) continue;
                String type = resource.getTagName();
                String key = type + "/" + resource.getAttribute("name");
                if (type.equals("string")) result.put(key, arguments(key, resource));
                if (!type.equals("string-array") && !type.equals("plurals")) continue;
                NodeList items = resource.getElementsByTagName("item");
                for (int index = 0; index < items.getLength(); index++) {
                    Element item = (Element) items.item(index);
                    if (type.equals("plurals")) {
                        List<String> args = arguments(key, item);
                        List<String> previous = result.put(key, args);
                        if (previous != null) assertEquals(directory + " " + key, previous, args);
                    } else {
                        String entry = key + "[" + index + "]";
                        result.put(entry, arguments(entry, item));
                    }
                }
            }
        }
        return result;
    }

    private static List<String> arguments(String key, Element text) {
        String value = text.getTextContent().trim();
        assertFalse(key, value.isEmpty());
        List<String> args = new ArrayList<>();
        Matcher matches = ARGUMENT.matcher(value);
        while (matches.find()) args.add(matches.group());
        Collections.sort(args);
        return args;
    }
}
