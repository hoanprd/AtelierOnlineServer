using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Advent Battle (Area 90) & Offline Ranking

    private const long RankingNpcIdBase = 900001;

    public AdventSeasonRow? TryGetActiveAdventSeasonRow()
    {
        var activeEvId = GetActiveAdventEventId();
        if (activeEvId <= 0) return null;
        return Config.AdventSeasons.FirstOrDefault(a => a.EventId == activeEvId);
    }

    public AdventSeasonRow GetActiveAdventSeasonRow()
    {
        var row = TryGetActiveAdventSeasonRow()
            ?? Config.AdventSeasons.FirstOrDefault(a => a.Active)
            ?? Config.AdventSeasons.FirstOrDefault();
        return row ?? new AdventSeasonRow(
            EventId: 1001,
            SeasonNo: 1,
            FactorId: 30001,
            Name: L("SRV_ADVENT_DEFAULT_NAME", "降臨バトル Vol.1"),
            Active: true,
            BossQuestDfs: [810010001, 810010002, 810010003],
            BossEnemyDfs: [810010001, 810010002, 810010003],
            BossLevels: [15, 50, 80],
            BonusCharaDfs: [5012, 5013],
            Note: "Default fallback");
    }

    private (string StartJst, string EndJst) GetAdventWindowStrings(AdventSeasonRow season)
    {
        var ev = Config.EventSchedules.FirstOrDefault(e => e.EventId == season.EventId);
        var start = !string.IsNullOrWhiteSpace(ev?.StartJst) ? ev.StartJst : "2020-01-01 00:00:00";
        var end = !string.IsNullOrWhiteSpace(ev?.EndJst) ? ev.EndJst : "2099-12-31 23:59:59";
        return (start, end);
    }

    private RankingMngInfoData BuildRankingMngInfoLocked(AdventSeasonRow season, int reqType, int reqCyc)
    {
        var (start, end) = GetAdventWindowStrings(season);
        var effectiveType = reqType > 0 ? reqType : (int)AoRankingType.Advent;
        var effectiveCyc = reqCyc > 0 ? reqCyc : season.SeasonNo;
        return new RankingMngInfoData
        {
            TYPE = effectiveType,
            CYC = effectiveCyc,
            NA = L($"SRV_ADVENT_{season.EventId}_NAME", season.Name),
            STATE = (int)AoRankingState.Active,
            START_DT = start,
            END_DT = end,
            LAST_UPDATE_DT = NowJstString(),
            FACTOR = season.FactorId
        };
    }

    public MiniRankingInfoData? BuildMiniRankingInfo(PlayerAccount acc)
    {
        if (!Config.Global.EnableMiniRanking) return null;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (!s.ClearedQuestDfs.Contains(100001001)) return null;
            var season = TryGetActiveAdventSeasonRow();
            if (season is null) return null;
            var (start, end) = GetAdventWindowStrings(season);
            var bestScore = s.AdventBestScores?.GetValueOrDefault(season.FactorId, 0) ?? 0;
            return new MiniRankingInfoData
            {
                df = season.FactorId,
                NA = L($"SRV_ADVENT_{season.EventId}_NAME", season.Name),
                type = (int)AoRankingType.Advent,
                wealth_df = (int)AoWealthType.AdventMedal,
                eneo = start,
                enec = end,
                charaDf = season.BonusCharaDfs.Length > 0 ? season.BonusCharaDfs : [],
                boostTime = [],
                reversal = 1.0,
                score = (int)Math.Clamp(bestScore, 0, int.MaxValue)
            };
        }
    }

    public RankingInfoListData BuildRankingSummary(PlayerAccount acc)
    {
        lock (_lock)
        {
            _ = GetOrLoadLocked(acc);
            var season = TryGetActiveAdventSeasonRow();
            if (season is null)
            {
                return new RankingInfoListData { LIST = [] };
            }
            return new RankingInfoListData
            {
                LIST =
                [
                    BuildRankingMngInfoLocked(season, (int)AoRankingType.Advent, season.SeasonNo)
                ]
            };
        }
    }

    private (RankingUserDataModel Self, List<RankingUserDataModel> SortedList) BuildLeaderboardLocked(
        PlayerAccount acc,
        PlayerGameState s,
        AdventSeasonRow season)
    {
        var heroDf = s.Party.MMB?.FirstOrDefault(m => m.DF == 1)?.DF ?? 1;
        var selfBest = s.AdventBestScores?.GetValueOrDefault(season.FactorId, 0) ?? 0;
        var entries = new List<RankingUserDataModel>
        {
            new()
            {
                ID = acc.Id,
                NA = !string.IsNullOrEmpty(acc.Name) ? acc.Name : L("SRV_DEF_ATELIER", "アトリエ"),
                RANK = 1,
                SCORE = selfBest,
                CH = heroDf,
                TTL_DF = s.EquippedTitle?.DF ?? 1,
                TTL_ST = s.EquippedTitle?.STP ?? 1
            }
        };

        var npcRows = Config.RankingRewards
            .Where(r => r.RewardKind.Equals("Npc", StringComparison.OrdinalIgnoreCase)
                && (r.FactorId == 0 || r.FactorId == season.FactorId))
            .ToList();
        for (var i = 0; i < npcRows.Count; i++)
        {
            var n = npcRows[i];
            entries.Add(new RankingUserDataModel
            {
                ID = RankingNpcIdBase + i,
                NA = string.IsNullOrWhiteSpace(n.NpcName) ? LF("SRV_RIVAL_FMT", "ライバル{0}", i + 1) : n.NpcName,
                RANK = 1,
                SCORE = Math.Max(0, n.NpcScore),
                CH = n.NpcCharaDf > 0 ? n.NpcCharaDf : 3,
                TTL_DF = n.NpcTitleDf > 0 ? n.NpcTitleDf : 1,
                TTL_ST = 1
            });
        }

        var sorted = entries
            .OrderByDescending(e => e.SCORE)
            .ThenBy(e => e.ID == acc.Id ? 0 : 1)
            .ThenBy(e => e.ID)
            .ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            sorted[i].RANK = i + 1;
        }
        var self = sorted.First(e => e.ID == acc.Id);
        return (self, sorted);
    }

    public TopRankingDataModel BuildTopRanking(PlayerAccount acc, int type, int cyc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var season = GetActiveAdventSeasonRow();
            var (self, sorted) = BuildLeaderboardLocked(acc, s, season);
            return new TopRankingDataModel
            {
                INFO = BuildRankingMngInfoLocked(season, type, cyc),
                SELF = self,
                LIST = [.. sorted]
            };
        }
    }

    public FriendRankingDataModel BuildFriendRanking(PlayerAccount acc, int type, int cyc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var season = GetActiveAdventSeasonRow();
            var (self, _) = BuildLeaderboardLocked(acc, s, season);
            return new FriendRankingDataModel
            {
                INFO = BuildRankingMngInfoLocked(season, type, cyc),
                SELF = self,
                LIST = [self]
            };
        }
    }

    public RankingTopRewardDataModel BuildRankingTopRewards(PlayerAccount acc, int type, int cyc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var season = GetActiveAdventSeasonRow();
            var (self, _) = BuildLeaderboardLocked(acc, s, season);
            var rewRows = Config.RankingRewards
                .Where(r => r.RewardKind.Equals("Rank", StringComparison.OrdinalIgnoreCase)
                    && (r.FactorId == 0 || r.FactorId == season.FactorId))
                .OrderBy(r => r.RankMin)
                .ToList();
            var rews = rewRows.Select(r => new RankingRewardInfoData
            {
                RANK_MIN = Math.Max(1, r.RankMin),
                RANK_MAX = Math.Max(r.RankMin, r.RankMax),
                BD_SCORE = r.ScoreThreshold,
                REW =
                [
                    new RankingRewardItemData
                    {
                        TYPE = (int)r.RewardType,
                        DF = r.RewardDf,
                        CNT = Math.Max(1, r.RewardCnt),
                        QTY = r.RewardType == AoRewardType.Item ? Math.Max(1, r.RewardQty) : 0,
                        TRT = 0,
                        LV = r.RewardType == AoRewardType.Item ? 1 : 0
                    }
                ]
            }).ToArray();
            return new RankingTopRewardDataModel
            {
                SELF = self,
                REW = rews
            };
        }
    }

    public RankingScoreRewardDataModel BuildRankingScoreRewards(PlayerAccount acc, int type, int cyc)
    {
        lock (_lock)
        {
            _ = GetOrLoadLocked(acc);
            var season = GetActiveAdventSeasonRow();
            var scoreRows = Config.RankingRewards
                .Where(r => r.RewardKind.Equals("Score", StringComparison.OrdinalIgnoreCase)
                    && (r.FactorId == 0 || r.FactorId == season.FactorId))
                .OrderBy(r => r.ScoreThreshold)
                .ToList();
            var rews = scoreRows.Select(r => new RankingScoreRewardInfoData
            {
                SCORE = r.ScoreThreshold,
                REW =
                [
                    new RankingRewardItemData
                    {
                        TYPE = (int)r.RewardType,
                        DF = r.RewardDf,
                        CNT = Math.Max(1, r.RewardCnt),
                        QTY = r.RewardType == AoRewardType.Item ? Math.Max(1, r.RewardQty) : 0,
                        TRT = 0,
                        LV = r.RewardType == AoRewardType.Item ? 1 : 0
                    }
                ]
            }).ToArray();
            return new RankingScoreRewardDataModel { REW_SCORE = rews };
        }
    }

    public RankingPartyInfoDataModel BuildRankingPartyInfo(PlayerAccount acc, long targetId, int factor)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (targetId >= RankingNpcIdBase)
            {
                var idx = (int)(targetId - RankingNpcIdBase);
                var npcRows = Config.RankingRewards
                    .Where(r => r.RewardKind.Equals("Npc", StringComparison.OrdinalIgnoreCase)
                        && (r.FactorId == 0 || r.FactorId == factor))
                    .ToList();
                var npc = idx >= 0 && idx < npcRows.Count ? npcRows[idx] : npcRows.FirstOrDefault();
                var cDf = npc?.NpcCharaDf > 0 ? npc.NpcCharaDf : 3;
                var nm = npc?.NpcName ?? L("SRV_RIVAL_DEFAULT", "ライバル");
                return new RankingPartyInfoDataModel
                {
                    RANKING_PROFILE = new UserDetailBaseData
                    {
                        UID = targetId,
                        UCD = $"NPC{targetId}",
                        NA = nm,
                        TTL = new DegreeInfoData { DF = npc?.NpcTitleDf > 0 ? npc.NpcTitleDf : 1, STP = 1 },
                        CMT = L("SRV_RIVAL_COMMENT", "よろしくお願いします！"),
                        LAR = 90,
                        LAT = NowJstString(),
                        LLT = NowJstString()
                    },
                    RANK_PARTY_INFO =
                    [
                        new PartyCharaInfoData
                        {
                            LV = 50,
                            LVCAP = 60,
                            DF = cDf,
                            MK = new AppearanceInfoData { NAME = nm, GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                            GRD = 4,
                            EXP = 0,
                            FDM = 0,
                            EQU = new EquipDataModel { AC = [] },
                            SUB = [],
                            INV = [],
                            CD_EQU = new EquipDataModel { AC = [] },
                            CD_V = new int[9]
                        }
                    ]
                };
            }

            var invById = BuildItemLookupLocked(s);
            var mmbs = s.Party.MMB ?? [];
            var partyInfo = new List<PartyCharaInfoData>();
            foreach (var f in (s.Party.FRM ?? []).OrderBy(x => x.NO))
            {
                var m = mmbs.FirstOrDefault(c => c.DF == f.DF);
                if (m is null) continue;
                var invList = new List<InventoryInfoData>();
                if (m.EQU is not null)
                {
                    foreach (var eid in new[] { m.EQU.HD, m.EQU.WR, m.EQU.WL, m.EQU.BD }.Concat((m.EQU.AC ?? []).Select(a => a.ID)))
                    {
                        if (eid > 0 && invById.TryGetValue(eid, out var it)) invList.Add(it);
                    }
                }
                var cdv = new int[9];
                if (m.CD_V is { Length: > 0 }) Array.Copy(m.CD_V, cdv, Math.Min(9, m.CD_V.Length));
                partyInfo.Add(new PartyCharaInfoData
                {
                    LV = m.LV,
                    LVCAP = m.LVCAP,
                    DF = m.DF,
                    MK = m.MK ?? new AppearanceInfoData(),
                    GRD = m.GRD,
                    EXP = m.EXP,
                    FDM = m.FDM,
                    EQU = m.EQU ?? new EquipDataModel { AC = [] },
                    SUB = s.SubEquips.TryGetValue(m.DF, out var subs) ? subs : [],
                    INV = invList,
                    CD_EQU = m.CD_EQU ?? new EquipDataModel { AC = [] },
                    CD_V = cdv
                });
            }

            return new RankingPartyInfoDataModel
            {
                RANKING_PROFILE = new UserDetailBaseData
                {
                    UID = acc.Id,
                    UCD = acc.Code,
                    NA = acc.Name,
                    TTL = s.EquippedTitle ?? new DegreeInfoData { DF = 1, STP = 1 },
                    CMT = s.ProfileComment ?? string.Empty,
                    LAR = 90,
                    LAT = NowJstString(),
                    LLT = NowJstString()
                },
                RANK_PARTY_INFO = [.. partyInfo]
            };
        }
    }

    private BattleFinishMiniRankingScoreData ProcessBattleScoreLocked(
        PlayerGameState s,
        BattleScoreRequest? scr,
        int areaId,
        IReadOnlyList<ActiveBattleEnemy> killed)
    {
        var season = GetActiveAdventSeasonRow();
        var factor = scr is { FACTOR: > 0 } ? scr.FACTOR : season.FactorId;
        var addScore = scr is { SCORE: > 0 } ? scr.SCORE : 0L;

        // If no client SCR was sent for an Advent Battle (Area 90), grant zero unless explicit score arrived
        // (EV=1001..1006 send SCR automatically via GetRankingCoroutine; EV=1007..1019 reward 9000 directly via RWD_WTH).
        if (addScore <= 0 && areaId != 90)
        {
            return new BattleFinishMiniRankingScoreData();
        }
        if (addScore <= 0)
        {
            var prev0 = s.AdventBestScores?.GetValueOrDefault(factor, 0) ?? 0;
            return new BattleFinishMiniRankingScoreData
            {
                total = (int)Math.Clamp(prev0, 0, int.MaxValue),
                add = 0,
                chara = 1.0,
                boost = 1.0,
                reversal = 1.0
            };
        }

        s.AdventBestScores ??= [];
        s.ClaimedRankingScoreMilestones ??= [];
        s.MiniRankingScores ??= [];
        s.Presents ??= [];

        var prevBest = s.AdventBestScores.GetValueOrDefault(factor, 0);
        var newBest = Math.Max(prevBest, addScore);
        s.AdventBestScores[factor] = newBest;
        s.MiniRankingScores[factor] = (int)Math.Clamp(newBest, 0, int.MaxValue);

        var scoreRewards = Config.RankingRewards
            .Where(r => r.RewardKind.Equals("Score", StringComparison.OrdinalIgnoreCase)
                && (r.FactorId == 0 || r.FactorId == factor)
                && r.ScoreThreshold > 0
                && newBest >= r.ScoreThreshold)
            .OrderBy(r => r.ScoreThreshold)
            .ToList();

        foreach (var r in scoreRewards)
        {
            var claimKey = $"{factor}:{r.ScoreThreshold}:{r.RewardType}:{r.RewardDf}";
            if (!s.ClaimedRankingScoreMilestones.Add(claimKey)) continue;

            if (r.RewardType == AoRewardType.Wealth && r.RewardDf > 0 && r.RewardCnt > 0)
            {
                s.Presents.Add(new PresentInfoData
                {
                    ID = ++s.NextItemId,
                    TTL = LF("SRV_ADVENT_SCORE_TITLE", "{0} スコア報酬", L($"SRV_ADVENT_{season.EventId}_NAME", season.Name)),
                    MSG = LF("SRV_ADVENT_SCORE_DESC", "スコア {0} 達成報酬です。", r.ScoreThreshold.ToString("N0")),
                    ICON = r.RewardDf,
                    EPR = "2099-12-31 23:59:59",
                    SND = NowJstString(),
                    ITEM = null,
                    WTH = [new PresentWealthInfoData { DF = r.RewardDf, CNT = r.RewardCnt }],
                    CHR = null
                });
            }
            else if (r.RewardType == AoRewardType.Item && r.RewardDf > 0 && r.RewardCnt > 0)
            {
                s.Presents.Add(new PresentInfoData
                {
                    ID = ++s.NextItemId,
                    TTL = LF("SRV_ADVENT_SCORE_TITLE", "{0} スコア報酬", L($"SRV_ADVENT_{season.EventId}_NAME", season.Name)),
                    MSG = LF("SRV_ADVENT_SCORE_DESC", "スコア {0} 達成報酬です。", r.ScoreThreshold.ToString("N0")),
                    ICON = 0, // Present Box rule: ICON=0 for item-only presents so client draws item sprite cleanly
                    EPR = "2099-12-31 23:59:59",
                    SND = NowJstString(),
                    ITEM = [new PresentItemInfoData { DF = r.RewardDf, CNT = r.RewardCnt, QTY = Math.Max(1, r.RewardQty), TRT = 0 }],
                    WTH = null,
                    CHR = null
                });
            }
        }

        return new BattleFinishMiniRankingScoreData
        {
            total = (int)Math.Clamp(newBest, 0, int.MaxValue),
            add = (int)Math.Clamp(addScore, 0, int.MaxValue),
            chara = 1.0,
            boost = 1.0,
            reversal = 1.0
        };
    }

    #endregion
}
