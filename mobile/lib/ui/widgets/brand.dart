import 'package:flutter/material.dart';

import '../theme.dart';

/// The "AREA" wordmark of the web header.
class Brand extends StatelessWidget {
  const Brand({super.key});

  @override
  Widget build(BuildContext context) {
    return const Padding(
      padding: EdgeInsets.only(top: 8, bottom: 24),
      child: Text(
        'AREA',
        textAlign: TextAlign.center,
        style: TextStyle(
          color: AreaColors.heading,
          fontFamily: displayFont,
          fontSize: 36,
          fontWeight: FontWeight.w800,
          letterSpacing: 6,
        ),
      ),
    );
  }
}
