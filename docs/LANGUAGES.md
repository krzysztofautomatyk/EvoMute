# Adding a language

1. In the settings choose **Add a language...**. The folder `%LOCALAPPDATA%\VoiceMute\languages` opens with `template.json`.
2. Copy it, for example to `de.json`. Set `_code` to `de` and `_name` to `Deutsch`.
3. Translate the values, not the keys. Keep `{0}`, `{1}` and so on.
4. Reopen the settings and choose the language. With "Same as Windows" it is used automatically on a system in that language.

Texts that are missing, empty or have other placeholders than the original appear in English and are named in the log. A file with
the code `pl` or `en` replaces the built-in language; use it to correct a text.

To build a language in, add the file to `src/VoiceMute.App/Languages` and its code to `Strings.BuiltIn`. The installer has its own
texts in `installer/VoiceMute.iss`. Right-to-left languages are not supported yet.
