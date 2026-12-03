# Question Chests — develop 6eb26a9

Close Unity. Place JourneyQuestionChests.patch beside Assets and ProjectSettings.
In Git Bash at the project root:

```bash
git switch develop
git apply --check JourneyQuestionChests.patch && git apply JourneyQuestionChests.patch
```

Open the gameplay scene outside Play Mode. Run:

**Quran Kids > Chests > Setup Ten Question Chests**

Then run **Quran Kids > Chests > Validate Question Chests**, review positions, and
SAVE THE SCENE. No automatic scene edits are performed just by importing the patch.
The setup keeps the original chest and spreads new copies around it, sampling
terrain height when available. Move the copies to your desired places and check
for obstacles/water. Repeating setup preserves existing positions and UI layout.

## Editable UI

Hierarchy: **Question Chest UI > Panel**. Activate Panel temporarily for editing.
Its children are Title, Question, Answer 1–4 (each with Label), Progress, and Score.
The Panel hides at runtime until a chest finishes opening. Edit language fonts via
JourneyLanguageTextStyle on each label; RTLTMPro handles Persian/Arabic shaping.

Each chest's **Chest Number** selects ten consecutive questions: 1 = 1–10,
2 = 11–20, ..., 10 = 91–100. Keep numbers unique. Questions and correct answers
were extracted from the supplied DOCX (the inline check marks), not guessed by
question number. All questions and options have English and Arabic translations.

The controller has a frozen Closed default state and no automatic transitions.
Start, Shake/Idle, and Opening play fully before the panel appears (about 4.67
seconds plus After Opening Delay). Effects start only after opening. Their new
additive, unlit URP shader avoids opaque black texture backgrounds. The original
shared materials are not overwritten.

At answer ten the final score appears for Result Seconds, then the panel fades
for Fade Seconds. Only one chest can run at a time. Player/camera input is blocked
while opening/answering; time pauses while the quiz is visible and is restored
when it closes. Completion is per Play session; no save system or rewards added.

## Local verification still required

Unity Editor and Android execution were unavailable in the authoring environment.
Static question/answer checks and patch application were verified. In Play Mode:

- Check all ten boxes start closed, with no particles or visible question panel.
- Click/tap each box nearby; UI buttons must not accidentally open boxes.
- Check the complete animation precedes the correct set of ten questions.
- Answer all ten and check fade, control restoration and another chest's questions.
- Switch languages and check fonts/long text at phone aspect ratios.
- Check the glow and timing in an Android build as well as Editor Play Mode.

Do not apply the older JourneyChestQuiz patches again after this patch.
