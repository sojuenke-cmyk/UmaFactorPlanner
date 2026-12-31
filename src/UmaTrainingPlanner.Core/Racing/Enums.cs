namespace UmaTrainingPlanner.Core.Racing;

/// <summary>バ場の種類。</summary>
public enum Surface { Turf, Dirt }

/// <summary>コースの回り方向。</summary>
public enum Turn { Right, Left, Straight }

/// <summary>バ場状態(良・稍重・重・不良)。</summary>
public enum GroundCondition { Firm, Good, Soft, Heavy }

/// <summary>距離区分。</summary>
public enum DistanceCategory { Sprint, Mile, Medium, Long }

/// <summary>脚質(大逃げ・逃げ・先行・差し・追込)。</summary>
public enum Strategy { Runaway, FrontRunner, PaceChaser, LateSurger, EndCloser }

/// <summary>適性ランク。</summary>
public enum Aptitude { S, A, B, C, D, E, F, G }

/// <summary>やる気(絶好調・好調・普通・不調・絶不調)。</summary>
public enum Mood { Great, Good, Normal, Bad, Awful }

/// <summary>基礎能力。</summary>
public enum StatKind { Speed, Stamina, Power, Guts, Wisdom }

/// <summary>レースの区間(序盤・中盤・終盤・最終盤)。</summary>
public enum RacePhase { Opening, Middle, Final, LastSpurt }

/// <summary>コース上の地形。</summary>
public enum CourseFeature { Corner, Straight, Uphill, Downhill }

/// <summary>スキルの種類(通常・レア/進化・固有)。</summary>
public enum SkillKind { Common, Rare, Unique }
