# Mettre à jour le site sur le VPS

À faire à chaque fois que le dossier `Web/` change. Le site est installé dans `/var/www/simon-arcade` et tourne avec pm2 sous le nom `simon-arcade`.

La base des scores (`server/data/scores.db`) reste sur le VPS : l'archive ne la contient pas, elle n'est donc jamais écrasée.

Remplace `UTILISATEUR@IP_DU_VPS` par ton identifiant et l'adresse du VPS.

## 1. Sur ton PC (PowerShell) : préparer et envoyer

Va dans le projet :
```powershell
cd "C:\Users\matpo\Documents\Bureau BIS\SimonArcade"
```
Crée l'archive du site, sans `node_modules` ni la base de test locale :
```powershell
tar -czf web.tar.gz --exclude=node_modules --exclude=data Web
```
Envoie-la sur le VPS :
```powershell
scp web.tar.gz UTILISATEUR@IP_DU_VPS:~
```
Connecte-toi au VPS :
```powershell
ssh UTILISATEUR@IP_DU_VPS
```

## 2. Sur le VPS : sauvegarder l'ancienne version

Copie de secours complète (site et scores), datée du jour :
```bash
sudo cp -a /var/www/simon-arcade /var/www/simon-arcade.bak-$(date +%F)
```

## 3. Installer la nouvelle version

Extrais l'archive par-dessus l'ancienne version :
```bash
sudo tar -xzf ~/web.tar.gz -C /var/www/simon-arcade --strip-components=1
```
```bash
sudo chown -R $USER:$USER /var/www/simon-arcade
```
Installe les dépendances (utile seulement si `package.json` a changé, mais sans risque sinon) :
```bash
cd /var/www/simon-arcade/server
```
```bash
npm ci --omit=dev
```

## 4. Redémarrer le serveur

```bash
pm2 restart simon-arcade
```
N'ajoute **pas** `--update-env` : pm2 garde la `ARCADE_KEY` enregistrée au premier lancement. Avec cette option, il reprendrait l'environnement de ta session, qui ne la contient pas.

Vérifie qu'il tourne et qu'il n'y a pas d'erreur :
```bash
pm2 status
```
```bash
pm2 logs simon-arcade --lines 20 --nostream
```
Tu dois voir `serveur compagnon sur http://localhost:5000`. Si la ligne `ARCADE_KEY absente` apparaît alors qu'il y avait une clé, relance pm2 avec la clé comme au premier déploiement.

## 5. Contrôler dans le navigateur

Ouvre https://simon.matheopoyot.fr/live et recharge avec **Ctrl+F5** (sinon le navigateur garde l'ancien CSS et l'ancien JavaScript).

Supprime ensuite l'archive envoyée :
```bash
rm ~/web.tar.gz
```

## En cas de problème : revenir à l'ancienne version

Remplace `AAAA-MM-JJ` par la date de la sauvegarde (`ls /var/www` les liste) :
```bash
sudo rm -rf /var/www/simon-arcade && sudo cp -a /var/www/simon-arcade.bak-AAAA-MM-JJ /var/www/simon-arcade
```
```bash
pm2 restart simon-arcade
```
Attention : les scores enregistrés depuis la sauvegarde sont perdus avec ce retour en arrière.
