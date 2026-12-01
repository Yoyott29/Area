import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:http/http.dart' as http;

void main() => runApp(const MaterialApp(home: ClickPage()));

// Minimal demo: kept in one file on purpose.
// For the real app: ui/ (views + view models) / data/ (services + repositories).
class ClickPage extends StatefulWidget {
  const ClickPage({super.key});

  @override
  State<ClickPage> createState() => _ClickPageState();
}

class _ClickPageState extends State<ClickPage> {
  // 10.0.2.2 = the host machine seen from the Android emulator.
  // On a real phone: use http://<LAN IP of the PC>:8080
  final _url = TextEditingController(text: 'http://10.0.2.2:8080');
  int? _count;
  String? _error;
  bool _loading = false;

  Future<void> _ping() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final res = await http
          .post(Uri.parse('${_url.text.trim()}/api/clicks'))
          .timeout(const Duration(seconds: 5));
      if (res.statusCode != 200) throw Exception('HTTP ${res.statusCode}');
      _count = (jsonDecode(res.body) as Map<String, dynamic>)['count'] as int;
    } catch (e) {
      _error = 'Server unreachable: $e';
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('AREA - demo')),
      body: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            TextField(
              controller: _url,
              decoration: const InputDecoration(labelText: 'Server URL'),
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _loading ? null : _ping,
              child: Text(_loading ? '...' : 'Ping server / +1 click'),
            ),
            const SizedBox(height: 16),
            if (_count != null)
              Text('Clicks in DB: $_count',
                  style: Theme.of(context).textTheme.headlineSmall),
            if (_error != null)
              Text(_error!, style: const TextStyle(color: Colors.red)),
          ],
        ),
      ),
    );
  }
}
