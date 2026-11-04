---
title: Le site devient une manette : le sabotage en direct
date: 2026-11-03
author: Mathéo Poyot
---
Le sujet demandait une communication directe entre le site et la borne. Je suis parti sur un **jeu asymétrique** : pendant qu'une personne joue sur la borne, les visiteurs de la page [Live](/live) peuvent la saboter.

Côté technique :

- un serveur **Node.js + Express** sert le site et une API REST pour les scores ;
- une connexion **WebSocket** relie la borne et les spectateurs en temps réel ;
- une **jauge d'énergie partagée** limite le chaos : elle se remplit plus vite quand il y a du monde, et chaque sabotage a un coût et un temps de recharge.

Quatre sabotages sont disponibles : rotation, permutation, turbo et blackout. Le joueur gagne un **bonus de points** s'il survit à une manche sabotée.

J'ai aussi ajouté un mode **Duo Classique** pour jouer à deux sur la borne.
