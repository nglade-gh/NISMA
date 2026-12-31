# NISMA_Lang — compilateur du langage NISMA

> **Mode legacy : ne pas modifier.** Voir [`../NOTICE-LANGAGE.md`](../NOTICE-LANGAGE.md).
> Seul Nicolas Glade peut autoriser une modification du langage ; les autres
> auteurs et agents IA ne doivent pas modifier `NISMA_Lang/`, `GUIDE.md` ni
> `LANGAGE.md` sans son accord explicite.

Contenu : `Lexer.cs`, `Parser.cs`, `Syntax.cs`, `Compiler.cs` et les tests
`tests/verify_*.py`. Le niveau naturel compile vers `NISMA_Core` ; le bloc
mécanique `## behaviour` est décrit dans `GUIDE.md` §4bis et `LANGAGE.md` §14.
