import 'package:flutter/material.dart';

void main() => runApp(MaterialApp(
  debugShowCheckedModeBanner: false,
  home: Scaffold(body: Column(children: [
    const SizedBox(height: 56, child: TextField(decoration: InputDecoration(labelText: 'Search'))),
    Expanded(child: ListView.builder(
      itemCount: 100, itemExtent: 64,
      itemBuilder: (_, i) => Row(children: [
        Image.asset('thumbnail.jpg', width: 64, height: 64, fit: BoxFit.cover),
        const SizedBox(width: 12), Text('Album ${i + 1}'),
      ]),
    )),
  ])),
));
