# EFP-6E.4.1 — saved character asset reconstruction

Baseline ac57c12925d1dac05a9eddffdcca0481d681b144, main verified identical. Scope: static source asset selection and authored rest measurements, NOT a posed runtime reconstruction or continuous collision authority. Reopened saved ZIP SHA256 9cf74609f6d7dc5956658dff91ae758670b4ed3f5073c6354d2e5981794e7260; BIC appearance6/race6, gender0, phenotype0, Appearance_Head2; armor slot2, sword slot16, dagger slot32, cloak slot64, belt slot1024. Read original base_2da.zip appearance, baseitems, capart, cloakmodel and phenotype tables. Human row6 RACE H, MODELTYPE P, WEAPONSCALE1, HELMET_SCALE_M1.05, HEAD_NAME head_g. Asset names below use pmh0 family. No game execution, assets published, override edits or runtime changes.

## Selected body assets (models_02.zip)

All filenames pmh0_<suffix>.mdl. Binary node tree, single-key static position/quaternion/scale, indexed render meshes; verified file length, hierarchy count, vertex indices and finite vertex positions. Bounds use referenced vertices and composed authored static transforms, not skin/dangly simulation. Table maps armor fields to capart NODENAME; head from BIC appearance. SHA256 of raw source member, not derived geometry.

| Suffix | Anchor | Vertices/faces | SHA256 |
|---|---|---:|---|
| neck001 | neck_g | 26/16 | fd2c5a552602985186fad6e39129d8c18bd504601c060304d7fd97e7f9d61449 |
| chest016 | torso_g | 132/136 | f8c587277d8737f884402f3165ad4f891a52193528a14ba84062c14f6db89527 |
| pelvis008 | pelvis_g | 150/90 | aae837a26f35441e02404ea9f898931830b3912c144ed9a2c072be967aaaff7a |
| shol015 | lshoulder_g | 74/46 | b2c439eacab39b602c1958fc9be50a9128e50ed8428217971710a865c9a91eb6 |
| shor015 | rshoulder_g | 74/46 | 83216f00c7f769904c45537393328de2dfc8ee44d93a201c12bed389711832b0 |
| bicepl004 | lbicep_g | 60/38 | b210ca8cb3e26654392476b84098139f60f97d4e078be034ab1a4886dcecf859 |
| bicepr004 | rbicep_g | 60/38 | 0ea7d4f051e6a6cc2cde570e35aba1a621438309a46e1ce0d4c45f46aa9f37c8 |
| forel016 | lforearm_g | 137/79 | 9308c7b5f41e56524100534f73776ed8bb4b54dc84522f632c4e0127f5a6ee1d |
| forer016 | rforearm_g | 137/79 | fd38e3dd899d4e3a9e0e9c264a2f6f347e7b32f0d9ce37bc143d0621ba344f9f |
| handl001 | lhand_g | 28/16 | 7c45efbbd6cf674c5984dfe0d72b35a4ff091c77ffa76c3f6c3ee86e7daee45c |
| handr001 | rhand_g | 28/16 | ae24184b249741e9921d59aef5034cbb4bc72997bec427aab20fd916398583b7 |
| legl004 | lthigh_g | 44/28 | 5afdb1c13a9a29628908105b7bbff574caefbe4c3888ef1ba2c0b52e828361f1 |
| legr004 | rthigh_g | 44/28 | 4d21621491886eb53ab23449669dbe001cb19e0d405c0a43776406d99103f6c5 |
| shinl008 | lshin_g | 46/32 | b0ecb913c3e0ef1001576a2793d3299addcc81e1cd71cd36f0bb321b7fc1bf69 |
| shinr008 | rshin_g | 46/32 | 84251f2ebe5601ffb5b1731fe099055a8a3318b247e48a02dcbb8429c90e9820 |
| footl004 | lfoot_g | 38/24 | 4d59fbadfa4d61f45d32dc0ae698a34aa7b872e8802736a3f1a4fc61b4d1bc60 |
| footr004 | rfoot_g | 40/24 | 44b8a9712c930d12dca1a9135582d04fac1a2d08d133d0896c6dd06ae56066dc |
| head002 | head_g | 89/164 | 9c8776e4b21694cfab73804d449ce5ff5e46a290df2b5abc1822e2b5f78ebe69 |

18 meshes, 1253 vertex records/932 faces. pmh0.mdl (xp2patch.zip ASCII, SHA256 23fc893a8d18df461052ef978f33b7805da9188546833c0620b3a6014117d45a) contains 56 dummy nodes, all 18 anchors resolved and authored world rotations identity. Rest union min(-.385815,-.2024173,-.00048901) max(.385820,.1733658,1.96060169), rounded local boxes translated to anchors. Chest/head are dangly (0x121), no claim rest positions enclose motion. Cloak row5 maps Model3 with HIDESHOL/HIDESHOR=1; omit shoulders in table-conditioned candidate (16 meshes, 1105 vertices/840 faces), rest width .7689996, same depth .3757831 and height1.9610907. Actual live visibility/graft not established.

## Equipment resources

| Filename | Source | Vertices/faces | SHA256 |
|---|---|---:|---|
| helm_026.mdl | models_01.zip | 250/186 | 4c1c327a7a0ae2b4a374a9b0e9c4e7872f4a233c6846a78f59899198a2a1f9ea |
| pmh0_cloak_003.mdl | xp2patch.zip ASCII | 212/354 | b60d6a6c7855f26337770474c4b5dd58b2d5ab3b6ba595307368d45cc671175c |
| wswls_b_061.mdl | models_02.zip | 52/34 | 5e02f0e5a07b29f3db66f3cde715e6d59698e07c7419b0339d08b279664fd180 |
| wswls_m_034.mdl | supplied file | 100/60 | 435e34e9e85973b2070217143a4ea806b56e58386a63234fa7af920655cbb4e6 |
| wswls_t_054.mdl | supplied file | 136/68 | 23d83ccdb4fca70322e73b0cebb5aa06b02ccb43377db86cc6bfd50ce78dd87a |
| wswdg_b_011.mdl | models_02.zip | 32/18 | 1806ab489a73ec1b206251120a112f0ea6cf5861c6336c54e1d726aa874b1c54 |
| wswdg_m_021.mdl | models_02.zip | 52/24 | 3968d1ee566c164a6b2a3eeab2ac88d62fc05b18021f9145546dac7440c71681 |
| wswdg_t_011.mdl | models_02.zip | 24/12 | 0877c8daef726b8316d02633d246a760902817b89e86b3e5342fab4aa03971d9 |

New sword models internal names match, 6932/8532 bytes; unused middle054 excluded. Common authored component coordinate union sword min(-.02586,-.20022,-.12786) max(.02595,.93144,.12802), span Y1.13166; dagger min(-.0368,-.14734,-.06979) max(.03717,.46469,.07136), span Y.61203. Not hand/world transforms. Cloak 212 weight rows, 16 distinct named anchors all in base skeleton, sums .999999–1.000001, valid face indices; bind and posed skin not yet evaluated. Helmet scale table value1.05 not applied to rest body bounds. Armor Belt/Robe both0; inventory belt BaseItem21 ModelType0 ItemClass it_belt is not evidence for pmh0_belt009 attachment. Do not include belt mesh by number alone. Ammo/creatureitem slots recorded E.3E.7, no demonstrated visible graft. 26 selected mesh assets total 2111 vertex records/1688 faces (before visibility); not rendered counts.

## Animation chain and next gate

Original xp2patch.zip chain pmh0 -> a_ba (165 animations) -> a_ba_non_combat (56) -> a_ba_med_weap (67) -> a_ba_custom (3 ASCII newanim declarations) -> a_ba_casts (19) -> null. Total 310 declarations, not unique names or resolved tracks. Binary header array counts only, no animation sampling; rigid static reader refused a_ba geometry due unsupported assertion, not missing source. Use existing Alloy MdlBinary/MdlBinaryPayload, ModelCache.Anim and PoseRig rather than extending static decoder into another production parser. EFP-6E.4.2: qualify inherited animation lookup, track interpolation/blends, bind/graft/skin/secondary motion and weapon attachment transforms on this exact character. Distinguish body, equipment and eye; no use of equipment reach as a locomotion radius without approved policy. E.4.1 closes static selection/measurement only. Continuous interval coverage, runtime asset precedence and native movement authority still blocked; no new tests in game, assets or code changes. EFP-5B/EFP-5D retained.
