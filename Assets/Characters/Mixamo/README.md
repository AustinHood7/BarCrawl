# Mixamo download checklist

Site: https://www.mixamo.com (free Adobe account)

## 1. Character (1 file)
Pick any character for now; animations retarget to any humanoid, so it can be swapped for a low-poly Schedule 1-style model later (you can also upload your own model to Mixamo's auto-rigger).

Download settings: **Format: FBX Binary (.fbx)**, **Skin: With Skin**, **Pose: T-pose** (or use your first animation downloaded With Skin as the character)
Save to: `Assets/Characters/Mixamo/`

## 2. Animations
For every animation, select your character first, then download with:
- **Format:** FBX Binary (.fbx)
- **Skin:** Without Skin
- **Frames per second:** 30
- **Keyframe reduction:** none
- Tick **In Place** in the right-hand panel BEFORE clicking Download (walks/runs). The game moves the character, not the animation.
- **Trim:** drag both handles fully to the ends so loops are clean. Leave Overdrive and Arm-Space at 50.

Save to: `Assets/Characters/Mixamo/Animations/`. Keep Mixamo's default file names.

### Required
| Search Mixamo for | Used for |
|---|---|
| Idle | sober standing |
| Walking | sober walk (In Place) |
| Running | sober sprint (In Place) |
| Drunk Idle | drunk standing |
| Drunk Walk | drunk walk (In Place) |
| Drunk Run Forward | drunk sprint (In Place) |
| Getting Up (or Stand Up) | getting up after a fall |

### Nice to have
| Search Mixamo for | Used for |
|---|---|
| Drunk Idle Variation | idle variety |
| Drunk Walking Turn | sharp drunk turns |
| Stumble Backwards (or any "stumble"/"stagger") | stagger reaction |
| Jump | jumping |

Exact names vary a little; anything close is fine. Tell Claude when the files are in and it will set up the import, the Animator and the drunk physics layer.
