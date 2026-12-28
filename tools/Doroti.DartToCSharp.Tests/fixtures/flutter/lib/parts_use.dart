// Written for Doroti.DartToCSharp.Tests; not a Flutter source. A library that imports the one in
// parts.dart, with and without a prefix.

import 'parts.dart';
import 'parts.dart' as p;

int usesFunctions() => aPublic(1) + mainPublic(2) + p.aPublic(3) + p.mainPublic(4);
int usesConstants({int pad = aConst}) => pad + aConst + p.aConst;
int usesTypes() => AShape(3).sides + p.AShape(5).sides + 4.aDoubled();
int usesTearOff() => [1, 2].map(aPublic).toList()[1] + [1, 2].map(p.aPublic).toList()[0];
