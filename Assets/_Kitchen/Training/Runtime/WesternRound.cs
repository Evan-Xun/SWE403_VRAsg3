using System;
using System.Collections.Generic;

namespace Kitchen.Training
{
    internal enum WesternItem { Chicken, Salad, RawTongs, CleanTongs, Probe, Plate, MeatKnife, VegetableKnife, Spatula, RedBoard, GreenBoard, Pan, Seasoning, Bowl }
    internal enum WesternStep { Prep, ScoreMeat, Cut, FetchDish, Bowl, Season, Pan, Sear, Flip, Cook, Probe, HeatOff, Scoop, Wash, Toss, Plate, Serve, Quiz, Complete }
    internal enum WesternRecovery { None, Decide, Review, Discard, Isolate, FirstWash, Counter, FinalWash }
    internal enum WesternContaminationChoice { ChangeTongs, DiscardAndClean, ServeSalad }
    internal enum WesternQuizChoice { ReplaceTongs, DiscardSalad, SanitizePlateAndTongs }
    internal enum WesternFirstAid { None, Pressure, Rinse, Clean, Dry, Dress, Glove, Discard, CleanBoard }

    internal sealed class WesternRound
    {
        public TrainingRoundScore Score { get; } = new();
        private readonly HashSet<WesternItem> contaminated = new();
        private readonly HashSet<WesternItem> fallen = new();

        public const int SafeTemperature = 74;
        internal const WesternContaminationChoice CorrectResponse = WesternContaminationChoice.DiscardAndClean;
        internal const WesternQuizChoice CorrectQuiz = WesternQuizChoice.SanitizePlateAndTongs;
        public const int VegetableStrokesRequired = 3;
        public bool ChickenStaged { get; private set; }
        public bool SaladStaged { get; private set; }
        public bool SaladInBowl { get; private set; }
        public int VegetableStrokes { get; private set; }
        public bool SaladCut => VegetableStrokes >= VegetableStrokesRequired;
        public WesternFirstAid FirstAid { get; private set; }
        public bool InPan { get; private set; }
        public bool Flipped { get; private set; }
        public bool Verified { get; private set; }
        public bool Heat { get; private set; }
        public bool HandsClean { get; private set; }
        public bool ChickenPlated { get; private set; }
        public bool SaladPlated { get; private set; }
        public bool SaladTossed { get; private set; }
        public bool CorePassed { get; private set; }
        public bool Completed { get; private set; }
        public bool LowTemperature { get; private set; }
        public bool SourceWasOnFloor { get; private set; }
        public WesternItem SourceTool { get; private set; }
        public WesternRecovery Recovery { get; private set; }
        public bool QuizPending => delivered && !Completed;
        public bool DecisionPending => Recovery == WesternRecovery.Decide || QuizPending;
        public bool? FirstContaminationAnswerCorrect { get; private set; }
        public bool QuizAnswerCorrect { get; private set; }
        public int? Reading { get; private set; }
        public string Feedback { get; private set; }
        public string Improvement { get; private set; }
        public int FeedbackVersion { get; private set; }
        public int CookingScore => Score.Cooking;
        public int SafetyScore => Score.Safety;
        public int Total => Score.Total;
        public int Stars => Score.Stars;
        public float FirstSide { get; private set; }
        public float SecondSide { get; private set; }
        public int SimulatedTemperature => 60 + (int)Math.Min(23f, Math.Max(0f, (SecondSide - 1.5f) * 6f));

        private bool seasoned, delivered;
        private int tosses;

        public WesternStep Step
        {
            get
            {
                if (Completed) return WesternStep.Complete;
                if (QuizPending) return WesternStep.Quiz;
                if (!ChickenStaged) return WesternStep.Prep;
                if (MeatStrokes < 3) return WesternStep.ScoreMeat;
                if (!seasoned) return WesternStep.Season;
                if (!SaladStaged) return WesternStep.Prep;
                if (!SaladCut) return WesternStep.Cut;
                if (!DishCollected && !ChickenPlated) return WesternStep.FetchDish;
                if (!SaladInBowl && !SaladPlated) return WesternStep.Bowl;
                if (!InPan && !ChickenPlated) return WesternStep.Pan;
                if (FirstSide < 2.5f) return WesternStep.Sear;
                if (!Flipped) return WesternStep.Flip;
                if (SecondSide < 1.5f) return WesternStep.Cook;
                if (!Verified) return WesternStep.Probe;
                if (Heat) return WesternStep.HeatOff;
                if (!ChickenPlated) return WesternStep.Scoop;
                if (!HandsClean) return WesternStep.Wash;
                if (!SaladTossed) return WesternStep.Toss;
                if (!ChickenPlated || !SaladPlated) return WesternStep.Plate;
                return WesternStep.Serve;
            }
        }

        public bool HasFallen(WesternItem item) => fallen.Contains(item);
        public bool IsContaminated(WesternItem item) => contaminated.Contains(item);
        public bool IsUnsafe(WesternItem item) => HasFallen(item) || IsContaminated(item);

        public void SetHeat(bool on) => Heat = on;

        public void AdvanceHeat(float seconds, bool panOnBurner)
        {
            if (!Heat || !InPan || !panOnBurner || !NormalPlay)
                return;
            if (Flipped) SecondSide += seconds;
            else FirstSide += seconds;
        }

        public bool Stage(WesternItem item)
        {
            if (!NormalPlay || IsUnsafe(item))
                return false;
            if (item == WesternItem.Chicken) ChickenStaged = true;
            else if (item == WesternItem.Salad && seasoned) SaladStaged = true;
            else return false;
            return true;
        }

        public int MeatStrokes { get; private set; }
        public bool DishCollected { get; private set; }
        public bool MeatReady => seasoned;
        public void PickDish() { if (SaladCut) DishCollected = true; }
        public void ScoreMeat()
        {
            if (NormalPlay && Step == WesternStep.ScoreMeat) MeatStrokes++;
        }

        public void WrongBoard(WesternItem food)
        {
            if (!NormalPlay) return;
            Penalize(TrainingScoreItem.Habits,"wrong-board-"+food,food == WesternItem.Chicken ?
                "Wrong board! Use the RED board and RED knife for chicken." :
                "Change boards! Use the GREEN board and GREEN knife for lettuce.");
        }

        public bool Scoop()
        {
            if (!NormalPlay || Step != WesternStep.Scoop || IsUnsafe(WesternItem.Spatula) ||
                IsUnsafe(WesternItem.Plate)) return false;
            InPan = false;
            ChickenPlated = true;
            return true;
        }

        public void CutVegetables()
        {
            if (!NormalPlay || Step != WesternStep.Cut || IsUnsafe(WesternItem.Salad))
                return;

            VegetableStrokes++;
        }

        public bool CutHand(WesternItem blade = WesternItem.VegetableKnife)
        {
            if (!NormalPlay || Completed || IsUnsafe(blade)) return false;
            HandsClean = false;
            contaminated.Add(blade);
            FirstAid = WesternFirstAid.Pressure;
            Say("Put down the knife. Stop food preparation.");
            return true;
        }

        public void SoilFood(WesternItem food, string cause)
        {
            if (delivered || !IsFood(food) || !contaminated.Add(food)) return;
            HandsClean = false;
            Penalize(TrainingScoreItem.Habits, cause + food, cause + " on " + food + ". Discard at Food Waste.");
        }

        public void BladeContact(WesternItem blade, WesternItem food)
        {
            bool wrong = blade == WesternItem.MeatKnife ? food != WesternItem.Chicken || Verified : food != WesternItem.Salad;
            if (!wrong && !IsUnsafe(blade)) return;
            contaminated.Add(blade);
            SoilFood(food, wrong ? "Wrong knife" : "Unsafe blade");
            if (wrong) Say(food == WesternItem.Salad ?
                "Wrong knife! Discard the lettuce. Use the GREEN knife and board." :
                "Wrong knife! Discard the chicken. Use the RED knife and board.");
        }

        public bool UnsafeFood => IsUnsafe(WesternItem.Salad) || IsUnsafe(WesternItem.Chicken);

        // A plate can receive the chopped leaves directly. Washing, tossing and
        // the cooked chicken checks still run before the dish can be served.
        public bool PutSaladOnPlate()
        {
            if (!NormalPlay || Step != WesternStep.Bowl || IsUnsafe(WesternItem.Salad) ||
                IsUnsafe(WesternItem.Plate)) return false;
            SaladPlated = true;
            return true;
        }

        public bool PutSaladInBowl()
        {
            if (!NormalPlay || Step != WesternStep.Bowl || IsUnsafe(WesternItem.Salad))
                return false;

            SaladInBowl = true;
            return true;
        }

        public void AdvanceFirstAid(WesternFirstAid action)
        {
            if (FirstAid != action)
                return;

            FirstAid = action switch
            {
                WesternFirstAid.Pressure => WesternFirstAid.Rinse,
                WesternFirstAid.Rinse => WesternFirstAid.Clean,
                WesternFirstAid.Clean => WesternFirstAid.Dry,
                WesternFirstAid.Dry => WesternFirstAid.Dress,
                WesternFirstAid.Dress => WesternFirstAid.Glove,
                WesternFirstAid.Glove => UnsafeFood ? WesternFirstAid.Discard : WesternFirstAid.CleanBoard,
                WesternFirstAid.CleanBoard => WesternFirstAid.None,
                _ => FirstAid
            };
        }

        public void WrongZone(WesternItem item)
        {
            if (NormalPlay)
                Penalize(TrainingScoreItem.Sequence, "zone-" + item, "Use the marked tray for " +
                    (item == WesternItem.Chicken ? "raw chicken." : "salad vegetables."));
        }

        public bool Season()
        {
            if (!Expect(WesternStep.Season, "season", "Make three shallow cuts in the chicken first."))
                return false;
            seasoned = true;
            return true;
        }

        public void TouchRawChicken(WesternItem tool)
        {
            if (!Verified && !Completed)
            {
                contaminated.Add(tool);
                if (tool != WesternItem.RawTongs)
                    Penalize(TrainingScoreItem.Habits, "raw-tool-" + tool, "Keep the clean tools away from raw poultry.");
            }
        }

        public void TouchCookedChicken(WesternItem tool)
        {
            if (Verified && IsUnsafe(tool) && contaminated.Add(WesternItem.Chicken))
                Penalize(TrainingScoreItem.Habits, "cooked-contamination", "Discard poultry touched by an unsafe tool.");
        }

        public void TouchPlate(WesternItem tool)
        {
            if (!IsUnsafe(tool) || !contaminated.Add(WesternItem.Plate))
                return;
            if (ChickenPlated) contaminated.Add(WesternItem.Chicken);
            if (SaladPlated) contaminated.Add(WesternItem.Salad);
            Penalize(TrainingScoreItem.Habits, "plate-contact", "An unsafe tool touched the plate. Rinse the plate before serving.");
        }

        public bool PutInPan(bool panOnBurner, WesternItem tool)
        {
            if (!Expect(WesternStep.Pan, "pan", "Get the ingredients ready and season the chicken first."))
                return false;
            if (!Heat || !panOnBurner)
            {
                Penalize(TrainingScoreItem.Sequence, "cold-pan", "Set the pan on burner 1 and turn its dial on.");
                return false;
            }
            if (tool != WesternItem.RawTongs || HasFallen(tool) || IsUnsafe(WesternItem.Chicken))
            {
                Penalize(TrainingScoreItem.Habits, "wrong-raw-tongs", "Use the raw-poultry tongs that have stayed off the floor.");
                return false;
            }
            InPan = true;
            HandsClean = false;
            return true;
        }

        public bool Flip(bool panOnBurner)
        {
            if (!Expect(WesternStep.Flip, "flip", "Wait until the first side is ready before flipping."))
                return false;
            if (!Heat || !panOnBurner)
            {
                Say("Put the pan over burner 1 and resume heat before flipping.");
                return false;
            }
            Flipped = true;
            return true;
        }

        public bool Measure(int temperature)
        {
            if (!Expect(WesternStep.Probe, "probe", "Cook both sides before checking the thickest part."))
                return false;
            if (IsUnsafe(WesternItem.Probe))
            {
                Penalize(TrainingScoreItem.Habits, "dirty-probe", "Rinse the probe before measuring again.");
                return false;
            }
            Reading = temperature;
            Verified = temperature >= SafeTemperature;
            LowTemperature = !Verified;
            if (Verified)
            {
                Say(temperature + " °C · temperature check passed.");
            }
            else
            {
                contaminated.Add(WesternItem.Probe);
                Say(temperature + " °C · keep cooking and rinse the probe before checking again.");
            }
            return true;
        }

        public void WashHands()
        {
            if (Completed) return;
            if (Recovery == WesternRecovery.FirstWash) Recovery = WesternRecovery.Counter;
            else if (Recovery == WesternRecovery.FinalWash)
            {
                Recovery = WesternRecovery.None;
                CorePassed = true;
                Say("Contamination cleared. Stage fresh vegetables and make a new salad.");
            }
            else if (Recovery != WesternRecovery.None)
            {
                WrongRecovery("wash-order", "Follow the current isolation or cleaning step first.");
                return;
            }
            HandsClean = true;
        }

        public void TouchSalad(WesternItem tool)
        {
            if (!SaladStaged || UnsafeFood || !IsUnsafe(tool) || Recovery != WesternRecovery.None ||
                FirstAid != WesternFirstAid.None || Completed)
                return;
            Penalize(TrainingScoreItem.Habits, "dirty-salad-tool", "A contaminated tool touched ready-to-eat vegetables.");
            StartContamination(tool);
        }

        public void Toss(WesternItem tool)
        {
            TouchSalad(tool);
            if (Recovery != WesternRecovery.None || !NormalPlay)
                return;
            if (tool != WesternItem.CleanTongs || !HandsClean)
            {
                Penalize(TrainingScoreItem.Habits, "salad-hygiene", "Wash hands and use clean tongs for the salad.");
                return;
            }
            if (!Expect(WesternStep.Toss, "toss", "Finish cooking and wash hands before mixing the salad."))
                return;
            if (++tosses < 2)
            {
                Say("Release the trigger, move the tongs, and toss once more.");
                return;
            }
            SaladTossed = true;
            CorePassed = true;
        }

        public void AnswerContamination(WesternContaminationChoice answer)
        {
            if (Recovery != WesternRecovery.Decide)
                return;

            var explanation = answer switch
            {
                WesternContaminationChoice.ChangeTongs => "Changing the tongs leaves the salad contaminated.",
                WesternContaminationChoice.DiscardAndClean => "Correct. Discard the salad and clean the affected items.",
                WesternContaminationChoice.ServeSalad => "Stop service. Contamination is possible even if the salad looks fine.",
                _ => null
            };
            if (explanation == null)
                return;

            FirstContaminationAnswerCorrect ??= answer == CorrectResponse;
            Recovery = WesternRecovery.Review;
            Say(explanation);
        }

        public void ReviewContacts()
        {
            if (Recovery == WesternRecovery.Review)
                Recovery = WesternRecovery.Discard;
        }

        public void CleanCounter()
        {
            if (Recovery == WesternRecovery.Counter)
                Recovery = WesternRecovery.FinalWash;
            else if (Recovery != WesternRecovery.None)
                WrongRecovery("counter-order", "Rinse the dirty tool and wash hands before cleaning the prep surface.");
        }

        public bool Discard(WesternItem item)
        {
            if (Completed || !IsUnsafe(item) || !IsFood(item))
                return false;
            if (!HasFallen(item) && FirstAid != WesternFirstAid.None && FirstAid != WesternFirstAid.Discard) return false;
            if (Recovery != WesternRecovery.None && item == WesternItem.Salad)
            {
                if (Recovery != WesternRecovery.Discard && !HasFallen(item))
                {
                    WrongRecovery("discard-order", "Review the contact chain before discarding the salad.");
                    return false;
                }
                Recovery = WesternRecovery.Isolate;
            }
            fallen.Remove(item);
            contaminated.Remove(item);
            if (FirstAid == WesternFirstAid.Discard && !UnsafeFood) FirstAid = WesternFirstAid.CleanBoard;
            if (item == WesternItem.Salad)
            {
                SaladStaged = SaladInBowl = SaladPlated = SaladTossed = false;
                VegetableStrokes = 0;
                tosses = 0;
            }
            else
            {
                MeatStrokes = 0;
                ChickenStaged = seasoned = InPan = Flipped = Verified = ChickenPlated = LowTemperature = false;
                FirstSide = SecondSide = 0f;
                Reading = null;
            }
            return true;
        }

        public bool Rinse(WesternItem item)
        {
            if (Completed || IsFood(item) || !IsUnsafe(item)) return false;
            if (Recovery != WesternRecovery.None)
            {
                if (item != SourceTool || Recovery != WesternRecovery.Isolate) return false;
                Recovery = WesternRecovery.FirstWash;
            }
            contaminated.Remove(item);
            fallen.Remove(item);
            Say("All clean! Keep the tool or put it down.");
            return true;
        }

        public bool Fall(WesternItem item)
        {
            if (Completed || !fallen.Add(item)) return false;
            if (IsFood(item)) SoilFood(item, "Floor contact");
            if (item == WesternItem.Plate)
            {
                if (ChickenPlated) contaminated.Add(WesternItem.Chicken);
                if (SaladPlated) contaminated.Add(WesternItem.Salad);
            }
            Say(IsFood(item) ? "WASTE · Dropped food clears in 2 seconds. No pickup needed."
                             : "Dropped tool! Hold it under running water.");
            return true;
        }

        public bool Plate(WesternItem food, WesternItem tool)
        {
            if (food != WesternItem.Salad || !ChickenPlated || !NormalPlay || !Verified || Heat || !HandsClean || !SaladTossed || !CorePassed)
            {
                Say("Finish cooking, turn off heat, and resolve the current safety step first.");
                return false;
            }
            if (IsUnsafe(tool) || tool != WesternItem.CleanTongs)
            {
                Penalize(TrainingScoreItem.Habits, "plate-tool-" + food, "Use the clean tongs for plating.");
                return false;
            }
            if (IsUnsafe(food) || IsUnsafe(WesternItem.Plate))
            {
                Penalize(TrainingScoreItem.Recognition, "dirty-plate-" + food, "Replace unsafe food and rinse the plate before plating.");
                return false;
            }
            SaladPlated = true;
            return true;
        }

        public bool Serve(bool plateAtPass)
        {
            if (delivered || FirstAid != WesternFirstAid.None) return false;
            if (Recovery != WesternRecovery.None || IsUnsafe(WesternItem.Salad))
            {
                Penalize(TrainingScoreItem.Response, "serve-contaminated", "Delivery blocked. Changing tongs cannot make contaminated salad safe.");
                return false;
            }
            if (LowTemperature && !Verified)
            {
                Penalize(TrainingScoreItem.Recognition, "serve-undercooked", "Delivery blocked. The chicken needs a passing temperature reading.");
                return false;
            }
            if (!NormalPlay || !CorePassed || !Verified || Heat || !HandsClean ||
                IsUnsafe(WesternItem.Chicken) || IsUnsafe(WesternItem.Plate))
            {
                Say("Delivery blocked. Finish the highlighted cooking or safety check.");
                return false;
            }
            if (!ChickenPlated || !SaladPlated || !plateAtPass)
            {
                Penalize(TrainingScoreItem.Quality, "incomplete-plate", "Put the clean plate with chicken and salad on the service tray.");
                return false;
            }
            delivered = true;
            return true;
        }

        public void AnswerQuiz(WesternQuizChoice answer)
        {
            if (!QuizPending)
                return;

            var explanation = answer switch
            {
                WesternQuizChoice.ReplaceTongs => "Replacing the tongs leaves the plate contaminated.",
                WesternQuizChoice.DiscardSalad => "The untouched salad can stay. Rinsing the plate alone is insufficient.",
                WesternQuizChoice.SanitizePlateAndTongs => "Correct. Clean and sanitize the plate and tongs. Keep the untouched salad.",
                _ => null
            };
            if (explanation == null)
                return;

            QuizAnswerCorrect = answer == CorrectQuiz;
            if (!QuizAnswerCorrect)
                explanation += " Clean and sanitize both the plate and the tongs.";
            Say(explanation);
            Completed = true;
        }

        private bool NormalPlay => !delivered && Recovery == WesternRecovery.None &&
            FirstAid == WesternFirstAid.None && fallen.Count == 0 && !UnsafeFood &&
            !IsUnsafe(WesternItem.MeatKnife) && !IsUnsafe(WesternItem.VegetableKnife);

        private void StartContamination(WesternItem tool)
        {
            SourceTool = tool;
            SourceWasOnFloor = HasFallen(tool);
            contaminated.Add(tool);
            contaminated.Add(WesternItem.Salad);
            HandsClean = false;
            Recovery = WesternRecovery.Decide;
            Say("Stop! What would you do?");
        }

        private bool Expect(WesternStep expected, string error, string message)
        {
            if (!NormalPlay) return false;
            if (Step == expected) return true;
            Penalize(TrainingScoreItem.Sequence, error, message);
            return false;
        }

        private void WrongRecovery(string error, string message) => Penalize(TrainingScoreItem.Response, error, message);

        private void Penalize(TrainingScoreItem area, string error, string text)
        {
            if (Score.Record(Step.ToString(), error, area, text))
                Improvement = text;
            Say(text);
        }

        private static bool IsFood(WesternItem item) => item == WesternItem.Chicken || item == WesternItem.Salad;

        private void Say(string text)
        {
            Feedback = text;
            FeedbackVersion++;
        }
    }
}
