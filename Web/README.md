# Simon Arcade — site compagnon

Site de présentation (accueil, lore, blog, scores) + serveur temps réel qui relie la borne aux spectateurs.

## Lancer en local

Nécessite Node.js 22.13 ou plus récent (SQLite intégré via `node:sqlite`).

```bash
cd Web/server
npm install
npm start
```

Le site est alors sur http://localhost:5000. Pour lancer en mode développement (redémarrage automatique) : `npm run dev`.

## Arborescence

- `server/index.js` : Express (site statique + API REST) et WebSocket `/ws`
- `server/sabotage.js` : jauge d'énergie partagée, coûts et cooldowns des sabotages
- `server/db.js` : scores en SQLite (`server/data/scores.db`, créé automatiquement)
- `public/` : pages HTML, CSS et JS du site
- `content/posts/*.md` : articles du blog. Ajouter un fichier Markdown avec l'en-tête `title`, `date`, `author` suffit.

## API

| Méthode | Route | Rôle |
| --- | --- | --- |
| POST | `/api/scores` | `{player_tag, score, game_mode, key}` envoyé par `ScoreSender` à la fin d'une partie (10 par minute et par adresse) |
| GET | `/api/scores?mode=ArcadeEvolution&limit=10` | Top d'un mode |
| GET | `/api/records` | Meilleur score de chaque mode, affiché dans le menu du jeu et sur la page d'accueil |
| GET | `/api/posts` | Articles du blog |

## WebSocket `/ws`

- `?role=arcade` (la borne, `ArcadeLink.cs`) envoie d'abord `hello {key}`, puis `game:start`, `game:round`, `game:over`, `game:idle`, `sabotage:applied`, et reçoit `sabotage {kind, by}`.
- `?role=viewer` (page Live) envoie `sabotage:request {kind, nick}`, et reçoit `state`, `feed`, `score:new`, `sabotage:accepted`/`sabotage:rejected`.

Sabotages disponibles : `rotate`, `swap`, `speed` (chrono réduit), `blackout`, `coffee` (tache de café), `duck` (le canard passe devant la roue, en 3D).

## Clé de la borne

Si la variable d'environnement `ARCADE_KEY` est définie, seuls les scores et la borne qui présentent cette clé sont acceptés.
Côté Unity, la même valeur va dans `Assets/Resources/SimonArcade/arcade-key.txt` (exclu de git), avant le build.
Elle bloque les faux scores envoyés à la main ; elle ne protège pas contre quelqu'un qui possède les fichiers du jeu.

Tests : `npm test` dans `Web/server`.

## Déploiement sur le VPS

Première installation ci-dessous. Pour mettre à jour un site déjà installé : voir [MISE-A-JOUR.md](MISE-A-JOUR.md).

1. Installer Node.js 22.13 ou plus récent sur le VPS, puis copier le dossier `Web/` (sans `node_modules` ni `data`).
2. Lancer le serveur en continu avec pm2 :
   ```bash
   cd Web/server && npm install --omit=dev
   sudo npm install -g pm2
   ARCADE_KEY=ta_cle pm2 start index.js --name simon-arcade && pm2 save && pm2 startup
   ```
3. Configurer Apache en reverse proxy : `sudo a2enmod proxy proxy_http proxy_wstunnel`, puis créer un VirtualHost dans `/etc/apache2/sites-available/simon-arcade.conf`. La règle `/ws` doit être placée **avant** la règle `/` :
   ```apache
   <VirtualHost *:80>
       ServerName simon.mondomaine.fr
       ProxyPreserveHost On
       ProxyPass        /ws ws://127.0.0.1:5000/ws
       ProxyPassReverse /ws ws://127.0.0.1:5000/ws
       ProxyPass        /   http://127.0.0.1:5000/
       ProxyPassReverse /   http://127.0.0.1:5000/
   </VirtualHost>
   ```
   Activer avec `sudo a2ensite simon-arcade.conf && sudo systemctl reload apache2`.
4. Activer le HTTPS : `sudo certbot --apache -d simon.mondomaine.fr`.
5. Dans Unity, remplacer les URL de développement :
   - `ScoreSender.apiUrl` → `https://simon.mondomaine.fr/api/scores`
   - `ArcadeLink.serverUrl` → `wss://simon.mondomaine.fr/ws?role=arcade`

## Côté Unity

- URL du WebSocket : champ `serverUrl` du composant `ArcadeLink`. Il est créé automatiquement par le `GameManager` ; il faut l'ajouter à la scène pour pouvoir le configurer.
- URL des scores : champ `apiUrl` de `ScoreSender`.
- En production, remplacer `localhost:5000` par l'adresse du serveur hébergé (`wss://…` si le site est en HTTPS).
