import 'package:flutter/material.dart';

/// The colours of the web client (src/web-client), so both look like one product.
abstract final class AreaColors {
  static const background = Color(0xFF0D1210);
  static const card = Color(0xFF101914);
  static const raised = Color(0xFF18211D);
  static const border = Color(0xFF29372F);
  static const outline = Color(0xFF53675E);
  static const text = Color(0xFFD8E4DE);
  static const heading = Color(0xFFF3F7F5);
  static const muted = Color(0xFFAAB9B1);
  static const accent = Color(0xFFFF8A3D);
  static const accentSoft = Color(0xFFFFB17E);
  static const success = Color(0xFF9DE0B5);
  static const error = Color(0xFFFF9A8B);
}

/// The web client's display font stack is monospace.
const displayFont = 'monospace';

ThemeData buildAreaTheme() {
  const scheme = ColorScheme.dark(
    primary: AreaColors.accent,
    onPrimary: AreaColors.background,
    secondary: AreaColors.accentSoft,
    onSecondary: AreaColors.background,
    surface: AreaColors.background,
    onSurface: AreaColors.text,
    onSurfaceVariant: AreaColors.muted,
    surfaceContainerHighest: AreaColors.raised,
    error: AreaColors.error,
    onError: AreaColors.background,
    outline: AreaColors.outline,
    outlineVariant: AreaColors.border,
  );
  final buttonShape =
      RoundedRectangleBorder(borderRadius: BorderRadius.circular(8));
  const buttonText = TextStyle(fontWeight: FontWeight.w700, fontSize: 15);
  OutlineInputBorder inputBorder(Color color, [double width = 1]) =>
      OutlineInputBorder(
        borderRadius: BorderRadius.circular(8),
        borderSide: BorderSide(color: color, width: width),
      );

  return ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    scaffoldBackgroundColor: AreaColors.background,
    appBarTheme: const AppBarTheme(
      backgroundColor: AreaColors.background,
      surfaceTintColor: Colors.transparent,
      shape: Border(bottom: BorderSide(color: AreaColors.border)),
      titleTextStyle: TextStyle(
        color: AreaColors.heading,
        fontFamily: displayFont,
        fontSize: 20,
        fontWeight: FontWeight.w800,
      ),
    ),
    cardTheme: CardThemeData(
      color: AreaColors.card,
      elevation: 0,
      margin: const EdgeInsets.only(bottom: 12),
      clipBehavior: Clip.antiAlias,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(12),
        side: const BorderSide(color: AreaColors.border),
      ),
    ),
    expansionTileTheme: const ExpansionTileThemeData(shape: Border()),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: AreaColors.background,
      border: inputBorder(AreaColors.outline),
      enabledBorder: inputBorder(AreaColors.outline),
      focusedBorder: inputBorder(AreaColors.accent, 2),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: const Size.fromHeight(48),
        shape: buttonShape,
        textStyle: buttonText,
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        minimumSize: const Size.fromHeight(48),
        backgroundColor: AreaColors.raised,
        foregroundColor: AreaColors.text,
        side: const BorderSide(color: AreaColors.outline),
        shape: buttonShape,
        textStyle: buttonText,
      ),
    ),
    textButtonTheme: TextButtonThemeData(
      style: TextButton.styleFrom(
        minimumSize: const Size(48, 48),
        foregroundColor: AreaColors.accentSoft,
        textStyle: buttonText,
      ),
    ),
    segmentedButtonTheme: SegmentedButtonThemeData(
      style: SegmentedButton.styleFrom(
        backgroundColor: AreaColors.raised,
        foregroundColor: AreaColors.text,
        selectedBackgroundColor: AreaColors.accent,
        selectedForegroundColor: AreaColors.background,
        side: const BorderSide(color: AreaColors.outline),
        shape: buttonShape,
        textStyle: buttonText,
      ),
    ),
    snackBarTheme: const SnackBarThemeData(
      backgroundColor: AreaColors.raised,
      contentTextStyle: TextStyle(color: AreaColors.heading),
    ),
  );
}
