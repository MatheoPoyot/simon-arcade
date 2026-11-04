---
title: Lancement du projet : un Simon, mais en arcade
date: 2026-10-01
author: Mathéo Poyot
---
Pour la SAÉ borne d'arcade, je voulais un jeu **compréhensible en 3 secondes** par quelqu'un qui passe dans le couloir. Le Simon coche toutes les cases : quatre couleurs, une séquence, on répète.

Le problème : un Simon classique devient vite monotone. Mon idée est donc de **casser la mémoire spatiale** du joueur :

- la roue **tourne** entre l'observation et le tour du joueur ;
- deux quadrants peuvent **échanger leur place** ;
- le joueur doit suivre la *couleur*, pas la position.

J'ai choisi **Unity** avec un export **WebGL**, et le kit Anatidae pour l'intégration à la borne (highscores, retour au menu, inactivité).
