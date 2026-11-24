---
title: Simon Arcade passe en 3D : un bureau, une roue et un canard
date: 2026-11-24
author: Mathéo Poyot
---
Le jeu fonctionnait bien en 2D. J'ai voulu aller plus loin et poser la roue **sur un vrai bureau**, rempli d'objets qui rappellent ma formation MMI.

![La table vue de dessus](/img/3d-table.jpg)

## Un schéma avant de modéliser

Avant de lancer Blender, j'ai validé un plan de la table vue de dessus et un schéma du mouvement de caméra. Il fallait garder des zones vides pour le score, le combo et l'aide des commandes.

Sur le bureau, chaque objet a sa raison d'être :

- l'**ordinateur** pour le développement web, la **tablette** et le **nuancier** pour le graphisme ;
- l'**appareil photo**, le **clap** et le **casque** pour l'audiovisuel ;
- la **manette** pour le jeu vidéo, les **post-it** pour la gestion de projet ;
- et un **canard en plastique**, parce qu'expliquer son bug à un canard, ça marche.

## Une caméra qui plonge

Dans le menu, on voit le bureau en biais. Quand on choisit un mode, la caméra passe au-dessus de la roue avant le décompte.

![Le menu du jeu en 3D](/img/3d-menu.jpg)

L'astuce technique : la table est construite **debout**, dans le plan de l'ancien jeu 2D. Seule la caméra donne l'impression qu'elle est horizontale. Les règles, les rotations et les permutations n'ont donc pas changé.

![La partie vue du dessus](/img/3d-partie.jpg)

## Un décor qui joue aussi

Le canard suit les couleurs du regard, sursaute quand on se trompe et saute de joie quand on réussit. Le code s'écrit à l'écran, la lampe s'éteint pendant un blackout et le clap claque au « GO ! ».

Les spectateurs ont aussi deux nouveaux [sabotages](/live) : renverser le café, ou envoyer le canard devant la roue.
