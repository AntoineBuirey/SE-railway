using Sandbox.ModAPI.Ingame;
using System;
using System.Collections;
using System.Collections.Generic;
using VRage.Game;
using VRage.Game.GUI;
using VRage.Game.GUI.TextPanel;
using VRageMath;

namespace IngameScript
{
    public class Display
    {
        const string RearDisplayProgrammableBlockTag = "(Train Display) (Rear)";

        IMyTextSurface _mainSurface;
        IMyTextSurface _keySurface;
        IMyTextSurface _rearMainSurface;
        IMyTextSurface _rearKeySurface;
        RectangleF _mainViewport;
        RectangleF _keyViewport;
        RectangleF _rearMainViewport;
        RectangleF _rearKeyViewport;
        bool _isSmallGrid;

        static readonly Color MainColor = new Color(12, 16, 22);
        static readonly Color SecondaryColor = new Color(25, 32, 42);
        static readonly Color FooterColor = new Color(20, 26, 35);
        static readonly Color RailColor = new Color(80, 95, 115);
        static readonly Color BarColor = new Color(35, 45, 55);
        static readonly Color SpeedBarFillColor = new Color(70, 145, 190);

        static readonly Color TextPrimaryColor = Color.White;
        static readonly Color TextSecondaryColor = Color.LightGray;
        static readonly Color TextDarkColor = Color.Black;
        static readonly Color WarningColor = Color.Orange;
        static readonly Color DangerColor = Color.Red;
        static readonly Color InactiveColor = Color.Crimson;
        static readonly Color AutoColor = Color.DeepSkyBlue;
        static readonly Color OpenDoorColor = Color.OrangeRed;
        static readonly Color HighlightTextColor = Color.Yellow;

        static readonly Color LocomotiveColor = new Color(85, 90, 92);
        static readonly Color LocomotiveAccentColor = new Color(255, 220, 0);
        static readonly Color LocomotiveWindowColor = new Color(28, 32, 30);
        static readonly Color LocomotiveRoofColor = new Color(55, 60, 62);
        static readonly Color LocomotiveLightColor = new Color(255, 245, 180);
        static readonly Color PassengerColor = new Color(55, 130, 200);
        static readonly Color PassengerWindowColor = new Color(210, 245, 255);
        static readonly Color CargoFrameColor = new Color(60, 70, 80);
        static readonly Color CargoGreenColor = new Color(45, 155, 95);
        static readonly Color CargoOrangeColor = new Color(215, 125, 35);
        static readonly Color CargoRibColor = new Color(0, 0, 0, 70);
        static readonly Color WheelColor = Color.LightGray;
        static readonly Color CouplingColor = Color.Gray;

        // Les 3 types possibles d'éléments du convoi
        public enum TrainUnitType
        {
            Locomotive,
            Passenger,
            Cargo
        }

        public Display(IMyProgrammableBlock programmableBlock, IMyGridTerminalSystem gridTerminalSystem, Action<string> echo)
        {
            _isSmallGrid = programmableBlock.CubeGrid.GridSizeEnum == MyCubeSize.Small;

            _mainSurface = programmableBlock.GetSurface(0);
            _mainSurface.ContentType = ContentType.SCRIPT;
            _mainSurface.Script = "";
            _mainViewport = new RectangleF(
                (_mainSurface.TextureSize - _mainSurface.SurfaceSize) / 2f,
                _mainSurface.SurfaceSize
            );

            if (_isSmallGrid && programmableBlock.SurfaceCount > 1)
            {
                _keySurface = programmableBlock.GetSurface(1);
                _keySurface.ContentType = ContentType.SCRIPT;
                _keySurface.Script = "";
                _keyViewport = new RectangleF(
                    (_keySurface.TextureSize - _keySurface.SurfaceSize) / 2f,
                    _keySurface.SurfaceSize
                );
            }

            if (_isSmallGrid)
            {
                List<IMyProgrammableBlock> rearDisplayBlocks = new List<IMyProgrammableBlock>();
                gridTerminalSystem.GetBlocksOfType(rearDisplayBlocks, block =>
                    block != programmableBlock && block.CustomName.IndexOf(RearDisplayProgrammableBlockTag, StringComparison.OrdinalIgnoreCase) >= 0
                );

                if (rearDisplayBlocks.Count > 1)
                {
                    echo("Un seul PB au maximum doit porter le tag d'affichage arrière : " + RearDisplayProgrammableBlockTag);
                }
                else if (rearDisplayBlocks.Count == 1)
                {
                    IMyProgrammableBlock rearDisplayBlock = rearDisplayBlocks[0];
                    _rearMainSurface = rearDisplayBlock.GetSurface(0);
                    _rearMainSurface.ContentType = ContentType.SCRIPT;
                    _rearMainSurface.Script = "";
                    _rearMainViewport = new RectangleF(
                        (_rearMainSurface.TextureSize - _rearMainSurface.SurfaceSize) / 2f,
                        _rearMainSurface.SurfaceSize
                    );

                    if (rearDisplayBlock.SurfaceCount > 1)
                    {
                        _rearKeySurface = rearDisplayBlock.GetSurface(1);
                        _rearKeySurface.ContentType = ContentType.SCRIPT;
                        _rearKeySurface.Script = "";
                        _rearKeyViewport = new RectangleF(
                            (_rearKeySurface.TextureSize - _rearKeySurface.SurfaceSize) / 2f,
                            _rearKeySurface.SurfaceSize
                        );
                    }
                    else
                    {
                        echo("Le PB d'affichage arrière doit avoir deux écrans.");
                    }
                }
            }
        }

        public void Update(bool locoActive, bool modeAuto, string direction, bool portesGaucheOuvertes, bool portesDroiteOuvertes, float vitesseActuelle, int limiteActuelle, int limiteSuivante, int distanceProchaineLimite, List<TrainUnitType> convoi)
        {
            bool frontActive = locoActive && direction == "FRONT";
            bool rearActive = locoActive && direction == "REAR";

            // Le PB principal représente l'extrémité avant du train.
            using (var frame = _mainSurface.DrawFrame())
            {
                if (_isSmallGrid)
                    DrawSmallMain(frame, _mainViewport, frontActive, modeAuto, portesGaucheOuvertes, portesDroiteOuvertes, vitesseActuelle, limiteActuelle, limiteSuivante, distanceProchaineLimite);
                else
                    DrawLargeMain(frame, frontActive, modeAuto, portesGaucheOuvertes, portesDroiteOuvertes, vitesseActuelle, limiteActuelle, limiteSuivante, distanceProchaineLimite, convoi);
            }

            if (_isSmallGrid && _keySurface != null)
            {
                using (var keyFrame = _keySurface.DrawFrame())
                {
                    DrawKeyboardScreen(keyFrame, _keyViewport, convoi, frontActive);
                }
            }

            // Le PB secondaire représente l'extrémité arrière et ne sert qu'à l'affichage petit bloc.
            if (_isSmallGrid && _rearMainSurface != null)
            {
                using (var rearFrame = _rearMainSurface.DrawFrame())
                {
                    DrawSmallMain(rearFrame, _rearMainViewport, rearActive, modeAuto, portesGaucheOuvertes, portesDroiteOuvertes, vitesseActuelle, limiteActuelle, limiteSuivante, distanceProchaineLimite);
                }
            }

            if (_isSmallGrid && _rearKeySurface != null)
            {
                using (var rearKeyFrame = _rearKeySurface.DrawFrame())
                {
                    DrawKeyboardScreen(rearKeyFrame, _rearKeyViewport, convoi, rearActive);
                }
            }
        }

        // --- DESSIN SCHÉMATIQUE DU TRAIN ---
        void DrawTrainDiagram(MySpriteDrawFrame frame, Vector2 center, float maxWidth, float unitHeight, List<TrainUnitType> convoi)
        {
            if (convoi == null || convoi.Count == 0) return;

            float gap = 5f;
            float maxUnitW = unitHeight * 2.1f;
            // Réduit automatiquement la largeur des wagons s'il y en a beaucoup
            float unitW = Math.Min(maxUnitW, (maxWidth - (convoi.Count - 1) * gap) / convoi.Count);
            float totalW = convoi.Count * unitW + (convoi.Count - 1) * gap;
            float startX = center.X - (totalW / 2f) + (unitW / 2f);

            // Trace le rail, puis dessine chaque véhicule avec ses roues et son attelage.
            float railY = center.Y + (unitHeight / 2f) + 3f;
            DrawRect(frame, new Vector2(center.X, railY), new Vector2(totalW + 14f, 2f), RailColor);

            for (int i = 0; i < convoi.Count; i++)
            {
                float x = startX + i * (unitW + gap);
                Vector2 pos = new Vector2(x, center.Y);

                // Attelage entre les véhicules
                if (i < convoi.Count - 1)
                {
                    DrawRect(frame, new Vector2(x + (unitW + gap) / 2f, center.Y + unitHeight * 0.25f), new Vector2(gap + 2f, 3f), CouplingColor);
                }

                // Roues (2 bogies par élément)
                float wheelSize = Math.Max(3f, unitHeight * 0.22f);
                float wheelY = center.Y + (unitHeight / 2f) + 1f;
                DrawCircle(frame, new Vector2(x - unitW * 0.28f, wheelY), wheelSize, WheelColor);
                DrawCircle(frame, new Vector2(x + unitW * 0.28f, wheelY), wheelSize, WheelColor);

                switch (convoi[i])
                {
                    case TrainUnitType.Locomotive:
                        DrawLocomotive(frame, pos, unitW, unitHeight);
                        break;

                    case TrainUnitType.Passenger:
                        DrawPassengerWagon(frame, pos, unitW, unitHeight);
                        break;

                    case TrainUnitType.Cargo:
                        DrawCargoWagon(frame, pos, unitW, unitHeight, i);
                        break;
                }
            }
        }

        void DrawLocomotive(MySpriteDrawFrame frame, Vector2 pos, float unitW, float unitHeight)
        {
            // Caisse rectangulaire de fret et toit surélevé.
            DrawRect(frame, pos + new Vector2(0, unitHeight * 0.08f), new Vector2(unitW * 0.96f, unitHeight * 0.72f), LocomotiveColor);
            DrawRect(frame, pos + new Vector2(0, -unitHeight * 0.30f), new Vector2(unitW * 0.96f, unitHeight * 0.12f), LocomotiveRoofColor);

            // Capot moteur central et bande de livrée jaune.
            DrawRect(frame, pos + new Vector2(0, unitHeight * 0.02f), new Vector2(unitW * 0.42f, unitHeight * 0.48f), LocomotiveRoofColor);
            DrawRect(frame, pos + new Vector2(0, unitHeight * 0.19f), new Vector2(unitW * 0.92f, unitHeight * 0.10f), LocomotiveAccentColor);

            // Cabines vitrées aux deux extrémités, avec phares en dessous.
            float cabOffset = unitW * 0.34f;
            float windowWidth = unitW * 0.17f;
            float windowHeight = unitHeight * 0.30f;
            float windowY = -unitHeight * 0.10f;

            DrawRect(frame, pos + new Vector2(-cabOffset, windowY), new Vector2(windowWidth, windowHeight), LocomotiveWindowColor);
            DrawRect(frame, pos + new Vector2(cabOffset, windowY), new Vector2(windowWidth, windowHeight), LocomotiveWindowColor);

            float lightOffset = unitW * 0.44f;
            float lightSize = Math.Max(2f, unitHeight * 0.10f);
            DrawCircle(frame, pos + new Vector2(-lightOffset, unitHeight * 0.24f), lightSize, LocomotiveLightColor);
            DrawCircle(frame, pos + new Vector2(lightOffset, unitHeight * 0.24f), lightSize, LocomotiveLightColor);
        }

        void DrawPassengerWagon(MySpriteDrawFrame frame, Vector2 pos, float unitW, float unitHeight)
        {
            // Caisse de la voiture et toit clair.
            DrawRect(frame, pos, new Vector2(unitW, unitHeight * 0.92f), PassengerColor);
            DrawRect(frame, pos - new Vector2(0, unitHeight * 0.42f), new Vector2(unitW * 0.96f, unitHeight * 0.14f), WheelColor);

            // Trois fenêtres alignées sur le flanc.
            float winW = unitW * 0.20f;
            float winH = unitHeight * 0.32f;
            for (int w = -1; w <= 1; w++)
            {
                DrawRect(frame, pos + new Vector2(w * (unitW * 0.30f), -unitHeight * 0.08f), new Vector2(winW, winH), PassengerWindowColor);
            }
        }

        void DrawCargoWagon(MySpriteDrawFrame frame, Vector2 pos, float unitW, float unitHeight, int index)
        {
            // Châssis du wagon, puis conteneur dont la couleur alterne selon sa position.
            DrawRect(frame, pos + new Vector2(0, unitHeight * 0.32f), new Vector2(unitW, unitHeight * 0.24f), CargoFrameColor);

            Color containerColor = (index % 2 == 0) ? CargoGreenColor : CargoOrangeColor;
            Vector2 contPos = pos - new Vector2(0, unitHeight * 0.08f);
            Vector2 contSize = new Vector2(unitW * 0.90f, unitHeight * 0.62f);
            DrawRect(frame, contPos, contSize, containerColor);

            // Nervures verticales dessinées sur la face du conteneur.
            for (int r = -2; r <= 2; r++)
            {
                DrawRect(frame, contPos + new Vector2(r * (contSize.X * 0.17f), 0), new Vector2(1.5f, contSize.Y * 0.85f), CargoRibColor);
            }
        }

        // --- MISE EN PAGE POUR PETIT BLOC ---
        void DrawSmallMain(MySpriteDrawFrame frame, RectangleF viewport, bool active, bool auto, bool pG, bool pD, float vit, int limAct, int limSuiv, int distanceProchaineLimite)
        {
            // Affiche les états en haut, les vitesses au centre et les portes en bas.
            Vector2 tl = viewport.Position;
            float w = viewport.Width;
            float h = viewport.Height;

            DrawRect(frame, viewport.Center, viewport.Size, MainColor);

            // Un seul badge indique VEILLE, ou le mode de conduite si ce côté est actif.
            float headerH = 34f;
            float badgeW = w - 16f;
            DrawRect(frame, tl + new Vector2(w / 2f, headerH / 2f), new Vector2(w, headerH), SecondaryColor);

            string statusText = !active ? "VEILLE" : (auto ? "AUTO" : "MANUEL");
            Color statusColor = !active ? InactiveColor : (auto ? AutoColor : WarningColor);
            DrawRect(frame, tl + new Vector2(w / 2f, headerH / 2f), new Vector2(badgeW, 24f), statusColor);
            DrawText(frame, statusText, tl + new Vector2(w / 2f, 8f), 0.52f, TextDarkColor, TextAlignment.CENTER);
            if (!active) return;

            // Grande vitesse en m/s, avec l'équivalent km/h en plus petit en dessous.
            float vitesseMaxActuelle = limAct / 3.6f;
            Color colVit = vit > vitesseMaxActuelle + 10f ? DangerColor : (vit > vitesseMaxActuelle ? HighlightTextColor : TextPrimaryColor);
            DrawText(frame, $"{vit:0}", tl + new Vector2(w * 0.30f, headerH + 14f), 2.0f, colVit, TextAlignment.CENTER);
            DrawText(frame, "m/s", tl + new Vector2(w * 0.30f, headerH + 66f), 0.50f, CouplingColor, TextAlignment.CENTER);
            DrawText(frame, $"{vit * 3.6f:0} km/h", tl + new Vector2(w * 0.30f, headerH + 88f), 0.38f, TextSecondaryColor, TextAlignment.CENTER);

            Vector2 posLimAct = tl + new Vector2(w * 0.72f, headerH + 34f);
            DrawCircle(frame, posLimAct, 58f, DangerColor);
            DrawCircle(frame, posLimAct, 46f, TextPrimaryColor);
            DrawText(frame, $"{limAct / 3.6f:0}", posLimAct - new Vector2(0, 14f), 0.8f, TextDarkColor, TextAlignment.CENTER);
            DrawText(frame, "m/s", posLimAct + new Vector2(0, 6f), 0.5f, TextDarkColor, TextAlignment.CENTER);

            Vector2 posLimSuiv = tl + new Vector2(w * 0.72f, headerH + 90f);
            DrawCircle(frame, posLimSuiv + new Vector2(8f, 0), 40f, WarningColor);
            DrawCircle(frame, posLimSuiv + new Vector2(8f, 0), 32f, FooterColor);
            DrawText(frame, $"{limSuiv / 3.6f:0}", posLimSuiv + new Vector2(8f, -9f), 0.56f, WarningColor, TextAlignment.CENTER);
            DrawText(frame, $"{distanceProchaineLimite} m", posLimSuiv + new Vector2(8f, 27f), 0.42f, TextSecondaryColor, TextAlignment.CENTER);

            // La barre représente une plage fixe de 0 à 100 m/s, avec les deux limites en repères.
            float barW = w - 20f;
            float barY = h - 56f;
            float barStartX = tl.X + 10f;
            DrawRect(frame, tl + new Vector2(w / 2f, barY), new Vector2(barW, 8f), BarColor);
            float ratio = MathHelper.Clamp(vit / 100f, 0f, 1f);
            float fillW = barW * ratio;
            DrawRect(frame, tl + new Vector2(10f + (fillW / 2f), barY), new Vector2(fillW, 8f), SpeedBarFillColor);
            float limiteActuelleX = barStartX + barW * MathHelper.Clamp((limAct / 3.6f) / 100f, 0f, 1f);
            float limiteSuivanteX = barStartX + barW * MathHelper.Clamp((limSuiv / 3.6f) / 100f, 0f, 1f);
            DrawRect(frame, new Vector2(limiteActuelleX, tl.Y + barY), new Vector2(3f, 16f), DangerColor);
            DrawRect(frame, new Vector2(limiteSuivanteX, tl.Y + barY), new Vector2(3f, 16f), HighlightTextColor);

            // Deux zones d'état indiquent si les portes gauche et droite sont ouvertes.
            float doorH = 38f;
            float doorW = (w - 16f) / 2f;
            float doorY = h - (doorH / 2f) - 6f;

            DrawRect(frame, tl + new Vector2(6f + doorW / 2f, doorY), new Vector2(doorW, doorH), pG ? OpenDoorColor : BarColor);
            DrawText(frame, pG ? "< G: OUVERT" : "< G: FERMÉ", tl + new Vector2(6f + doorW / 2f, doorY - 8f), 0.50f, pG ? HighlightTextColor : TextSecondaryColor, TextAlignment.CENTER);

            DrawRect(frame, tl + new Vector2(w - 6f - doorW / 2f, doorY), new Vector2(doorW, doorH), pD ? OpenDoorColor : BarColor);

            DrawText(frame, pD ? "D: OUVERT >" : "D: FERMÉ >", tl + new Vector2(w - 6f - doorW / 2f, doorY - 8f), 0.50f, pD ? HighlightTextColor : TextSecondaryColor, TextAlignment.CENTER);
        }

        // --- MISE EN PAGE POUR GRAND BLOC ---
        void DrawLargeMain(MySpriteDrawFrame frame, bool active, bool auto, bool pG, bool pD, float vit, int limAct, int limSuiv, int distanceProchaineLimite, List<TrainUnitType> convoi)
        {
            // Répartit les indicateurs d'état, les portes latérales, les vitesses et le train en bas.
            Vector2 topLeft = _mainViewport.Position;
            float w = _mainViewport.Width;
            float h = _mainViewport.Height;
            DrawRect(frame, _mainViewport.Center, _mainViewport.Size, MainColor);
            // Un seul badge indique VEILLE, ou le mode de conduite si ce côté est actif.
            float headerH = 42f;
            DrawRect(frame, topLeft + new Vector2(w / 2f, headerH / 2f), new Vector2(w, headerH), SecondaryColor);
            string statusText = !active ? "VEILLE" : (auto ? "AUTO" : "MANUEL");
            Color statusColor = !active ? InactiveColor : (auto ? AutoColor : WarningColor);
            DrawRect(frame, topLeft + new Vector2(w / 2f, headerH / 2f), new Vector2(125f, 28f), statusColor);
            DrawText(frame, statusText, topLeft + new Vector2(w / 2f, 11f), 0.7f, TextDarkColor, TextAlignment.CENTER);
            if (!active) return;

            // Portes latérales à gauche et à droite de la zone centrale.
            float footerH = 44f;
            float doorW = 85f;
            float doorH = h - headerH - footerH - 12f;
            float doorY = headerH + 6f + (doorH / 2f);
            DrawRect(frame, topLeft + new Vector2(doorW / 2f + 8f, doorY), new Vector2(doorW, doorH), pG ? OpenDoorColor : BarColor);
            DrawText(frame, "PORTES G", topLeft + new Vector2(doorW / 2f + 8f, doorY - 25f), 0.55f, TextPrimaryColor, TextAlignment.CENTER);
            DrawText(frame, pG ? "OUVERT" : "FERMÉ", topLeft + new Vector2(doorW / 2f + 8f, doorY + 5f), 0.65f, pG ? HighlightTextColor : TextSecondaryColor, TextAlignment.CENTER);
            DrawRect(frame, topLeft + new Vector2(w - doorW / 2f - 8f, doorY), new Vector2(doorW, doorH), pD ? OpenDoorColor : BarColor);
            DrawText(frame, "PORTES D", topLeft + new Vector2(w - doorW / 2f - 8f, doorY - 25f), 0.55f, TextPrimaryColor, TextAlignment.CENTER);
            DrawText(frame, pD ? "OUVERT" : "FERMÉ", topLeft + new Vector2(w - doorW / 2f - 8f, doorY + 5f), 0.65f, pD ? HighlightTextColor : TextSecondaryColor, TextAlignment.CENTER);
            // Grande vitesse en m/s, avec l'équivalent km/h en plus petit en dessous.
            float centerX = w / 2f;
            float vitesseMaxActuelle = limAct / 3.6f;
            Color colVitesse = vit > vitesseMaxActuelle + 10f ? DangerColor : (vit > vitesseMaxActuelle ? HighlightTextColor : TextPrimaryColor);
            DrawText(frame, $"{vit:0}", topLeft + new Vector2(centerX - 35f, headerH + 12f), 2.1f, colVitesse, TextAlignment.CENTER);
            DrawText(frame, "m/s", topLeft + new Vector2(centerX - 35f, headerH + 67f), 0.55f, CouplingColor, TextAlignment.CENTER);
            DrawText(frame, $"{vit * 3.6f:0} km/h", topLeft + new Vector2(centerX - 35f, headerH + 89f), 0.40f, TextSecondaryColor, TextAlignment.CENTER);
            Vector2 posLimAct = topLeft + new Vector2(centerX + 55f, headerH + 34f);
            DrawCircle(frame, posLimAct, 64f, DangerColor);
            DrawCircle(frame, posLimAct, 52f, TextPrimaryColor);
            DrawText(frame, $"{limAct / 3.6f:0}", posLimAct - new Vector2(0, 10f), 0.74f, TextDarkColor, TextAlignment.CENTER);
            DrawText(frame, "m/s", posLimAct + new Vector2(0, 14f), 0.36f, TextDarkColor, TextAlignment.CENTER);
            Vector2 posLimSuiv = topLeft + new Vector2(centerX + 55f, headerH + 92f);
            DrawText(frame, "SUIV. m/s", posLimSuiv - new Vector2(39f, 8f), 0.42f, TextSecondaryColor, TextAlignment.CENTER);
            DrawCircle(frame, posLimSuiv + new Vector2(10f, 0), 42f, WarningColor);
            DrawCircle(frame, posLimSuiv + new Vector2(10f, 0), 34f, FooterColor);
            DrawText(frame, $"{limSuiv / 3.6f:0}", posLimSuiv + new Vector2(10f, -10f), 0.60f, WarningColor, TextAlignment.CENTER);
            DrawText(frame, $"DIST. {distanceProchaineLimite} m", posLimSuiv + new Vector2(10f, 29f), 0.48f, TextSecondaryColor, TextAlignment.CENTER);
            // La barre représente une plage fixe de 0 à 100 m/s, avec les deux limites en repères.
            float barW = w - (doorW * 2f) - 36f;
            float barY = h - footerH - 14f;
            float barStartX = centerX - (barW / 2f);
            DrawRect(frame, topLeft + new Vector2(centerX, barY), new Vector2(barW, 9f), BarColor);
            float ratio = MathHelper.Clamp(vit / 100f, 0f, 1f);
            float fillW = barW * ratio;
            DrawRect(frame, topLeft + new Vector2(barStartX + (fillW / 2f), barY), new Vector2(fillW, 9f), SpeedBarFillColor);
            float limiteActuelleX = barStartX + barW * MathHelper.Clamp((limAct / 3.6f) / 100f, 0f, 1f);
            float limiteSuivanteX = barStartX + barW * MathHelper.Clamp((limSuiv / 3.6f) / 100f, 0f, 1f);
            DrawRect(frame, topLeft + new Vector2(limiteActuelleX, barY), new Vector2(3f, 17f), DangerColor);
            DrawRect(frame, topLeft + new Vector2(limiteSuivanteX, barY), new Vector2(3f, 17f), HighlightTextColor);
            // Barre inférieure avec dessin visuel du train
            DrawRect(frame, topLeft + new Vector2(w / 2f, h - footerH / 2f), new Vector2(w, footerH), FooterColor);
            DrawTrainDiagram(frame, topLeft + new Vector2(w / 2f, h - footerH / 2f - 2f), w - 24f, 22f, convoi);
        }
        
        // --- ÉCRAN DU CLAVIER (Surface 1) ---
        void DrawKeyboardScreen(MySpriteDrawFrame frame, RectangleF viewport, List<TrainUnitType> convoi, bool active)
        {
            // Colore le fond selon l'état de la locomotive et centre le schéma du convoi.
            Vector2 center = viewport.Center;
            float w = viewport.Width;
            DrawRect(frame, center, viewport.Size, MainColor);
            if (!active) return;

            float unitH = 24f;
            DrawTrainDiagram(frame, center - new Vector2(0, 2f), w - 20f, unitH, convoi);
        }
        

        
        // --- UTILITAIRES DE DESSIN ---
        // Dessine un rectangle plein, utilisé pour les fonds et les éléments du train.
        void DrawRect(MySpriteDrawFrame frame, Vector2 pos, Vector2 size, Color color)
        {
            frame.Add(new MySprite() { Type = SpriteType.TEXTURE, Data = "SquareSimple", Position = pos, Size = size, Color = color, Alignment = TextAlignment.CENTER });
        }
        // Dessine un cercle plein, notamment pour les roues et les phares.
        void DrawCircle(MySpriteDrawFrame frame, Vector2 pos, float diameter, Color color)
        {
            frame.Add(new MySprite() { Type = SpriteType.TEXTURE, Data = "Circle", Position = pos, Size = new Vector2(diameter, diameter), Color = color, Alignment = TextAlignment.CENTER });
        }

        // Affiche un libellé avec son alignement, sa taille et sa couleur.
        void DrawText(MySpriteDrawFrame frame, string text, Vector2 pos, float scale, Color color, TextAlignment align)
        {
            frame.Add(new MySprite() { Type = SpriteType.TEXT, Data = text, Position = pos, RotationOrScale = scale, Color = color, Alignment = align, FontId = "White" });
        }
    }

    internal sealed class Program : MyGridProgram
    {
        Display _display;
        string _direction = "FRONT";
        float _vitesseActuelle = 68.5f / 3.6f;

        public Program()
        {
            _display = new Display(Me, GridTerminalSystem, Echo);
        }

        public void Main(string argument, UpdateType updateSource)
        {
            string[] commandParts = (argument ?? "").Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (commandParts.Length == 1 && string.Equals(commandParts[0], "switch", StringComparison.OrdinalIgnoreCase))
            {
                _direction = _direction == "FRONT" ? "REAR" : "FRONT";
            }
            else if (commandParts.Length > 0 && string.Equals(commandParts[0], "set", StringComparison.OrdinalIgnoreCase))
            {
                float newSpeed;
                if (commandParts.Length == 2 &&
                    float.TryParse(commandParts[1], out newSpeed) &&
                    !float.IsNaN(newSpeed) && !float.IsInfinity(newSpeed) && newSpeed >= 0f)
                {
                    _vitesseActuelle = newSpeed;
                    Echo("Vitesse de test : " + _vitesseActuelle + " m/s");
                }
                else
                {
                    Echo("Usage : set <vitesse en m/s>, par exemple : set 26.4");
                }
            }

            bool locoActive = true;
            bool modeAuto = true;
            bool portesGaucheOuvertes = false;
            bool portesDroiteOuvertes = true;
            int limiteActuelle = 80;
            int limiteSuivante = 50;
            int distanceProchaineLimite = 250;

            List<Display.TrainUnitType> convoi = new List<Display.TrainUnitType>()
            {
                Display.TrainUnitType.Locomotive,
                Display.TrainUnitType.Passenger,
                Display.TrainUnitType.Passenger,
                Display.TrainUnitType.Cargo,
                Display.TrainUnitType.Cargo,
                Display.TrainUnitType.Cargo,
                Display.TrainUnitType.Locomotive
            };

            _display.Update(locoActive, modeAuto, _direction, portesGaucheOuvertes, portesDroiteOuvertes, _vitesseActuelle, limiteActuelle, limiteSuivante, distanceProchaineLimite, convoi);
        }
    }
}