#pragma once
/*
 * dumped by @maxfwu
 * dumped at: Sat Dec 05 03:30:44 PM 2026
 * total offsets: 994
*/

#include <cstdint>
#include <string>
namespace Offsets {
    inline std::string ClientVersion = "version-a6be0dc9d0dd480e";

    namespace AirProperties {
         inline constexpr uintptr_t AirDensity = 0x18;
         inline constexpr uintptr_t GlobalWind = 0x3c;
    }

    namespace Alloc {
         inline constexpr uintptr_t Malloc = 0x4c465e0;
         inline constexpr uintptr_t SharedRelease = 0x72cb60;
    }

    namespace AnimationTrack {
         inline constexpr uintptr_t Animation = 0xa0;
         inline constexpr uintptr_t Animator = 0xf8;
         inline constexpr uintptr_t IsPlaying = 0xa40;
         inline constexpr uintptr_t Looped = 0xcd;
         inline constexpr uintptr_t Speed = 0xbc;
         inline constexpr uintptr_t TimePosition = 0xc0;
    }

    namespace Animator {
         inline constexpr uintptr_t ActiveAnimations = 0x920;
    }

    namespace Atmosphere {
         inline constexpr uintptr_t Color = 0xa0;
         inline constexpr uintptr_t Decay = 0xac;
         inline constexpr uintptr_t Density = 0xb8;
         inline constexpr uintptr_t Glare = 0xbc;
         inline constexpr uintptr_t Haze = 0xc0;
         inline constexpr uintptr_t Offset = 0xc4;
    }

    namespace Attachment {
         inline constexpr uintptr_t Position = 0xac;
         inline constexpr uintptr_t Visible = 0xc4;
    }

    namespace Attribute {
         inline constexpr uintptr_t Key = 0x0;
         inline constexpr uintptr_t Size = 0x58;
         inline constexpr uintptr_t ToNext = 0x10;
         inline constexpr uintptr_t ToNextAlt = 0x0;
         inline constexpr uintptr_t ToValue = 0x20;
         inline constexpr uintptr_t ToValueAlt = 0x30;
         inline constexpr uintptr_t Value = 0x8;
    }

    namespace AttributesMap {
         inline constexpr uintptr_t Attributes = 0x10;
         inline constexpr uintptr_t Length = 0x0;
    }

    namespace BasePart {
         inline constexpr uintptr_t CastShadow = 0x120;
         inline constexpr uintptr_t ClusterNode = 0x180;
         inline constexpr uintptr_t Color3 = 0x11c;
         inline constexpr uintptr_t LocalTransparencyModifier = 0x110;
         inline constexpr uintptr_t Locked = 0x121;
         inline constexpr uintptr_t Massless = 0x122;
         inline constexpr uintptr_t Primitive = 0x178;
         inline constexpr uintptr_t Reflectance = 0xf4;
         inline constexpr uintptr_t Shape = 0x1c0;
         inline constexpr uintptr_t Transparency = 0x118;
    }

    namespace Beam {
         inline constexpr uintptr_t Attachment0 = 0x148;
         inline constexpr uintptr_t Attachment1 = 0x158;
         inline constexpr uintptr_t Brightness = 0x168;
         inline constexpr uintptr_t CurveSize0 = 0x16c;
         inline constexpr uintptr_t CurveSize1 = 0x170;
         inline constexpr uintptr_t LightEmission = 0x174;
         inline constexpr uintptr_t LightInfluence = 0x178;
         inline constexpr uintptr_t Texture = 0x128;
         inline constexpr uintptr_t TextureLength = 0x184;
         inline constexpr uintptr_t TextureSpeed = 0x18c;
         inline constexpr uintptr_t Width0 = 0x190;
         inline constexpr uintptr_t Width1 = 0x194;
         inline constexpr uintptr_t ZOffset = 0x198;
    }

    namespace BloomEffect {
         inline constexpr uintptr_t Enabled = 0x98;
         inline constexpr uintptr_t Intensity = 0xa0;
         inline constexpr uintptr_t Size = 0xa4;
         inline constexpr uintptr_t Threshold = 0xa8;
    }

    namespace BlurEffect {
         inline constexpr uintptr_t Enabled = 0x98;
         inline constexpr uintptr_t Size = 0xa0;
    }

    namespace ByteCode {
         inline constexpr uintptr_t Pointer = 0x10;
         inline constexpr uintptr_t Size = 0x20;
    }

    namespace CachedItem {
         inline constexpr uintptr_t FileMeshData = 0x28;
    }

    namespace Camera {
         inline constexpr uintptr_t CFrame = 0xc0;
         inline constexpr uintptr_t CameraSubject = 0xb0;
         inline constexpr uintptr_t CameraType = 0x120;
         inline constexpr uintptr_t FieldOfView = 0x128;
         inline constexpr uintptr_t Focus = 0xf0;
         inline constexpr uintptr_t ImagePlaneDepth = 0x2d4;
         inline constexpr uintptr_t Position = 0xe4;
         inline constexpr uintptr_t Rotation = 0xc0;
         inline constexpr uintptr_t Viewport = 0x284;
         inline constexpr uintptr_t ViewportInt16 = 0x284;
         inline constexpr uintptr_t ViewportSize = 0x2c4;
    }

    namespace CharacterMesh {
         inline constexpr uintptr_t BaseTextureId = 0xb0;
         inline constexpr uintptr_t BodyPart = 0x130;
         inline constexpr uintptr_t MeshId = 0xe0;
         inline constexpr uintptr_t OverlayTextureId = 0x110;
    }

    namespace ChunkMeshShape {
         inline constexpr uintptr_t IndexPtr = 0x38;
         inline constexpr uintptr_t TriangleCount = 0x40;
         inline constexpr uintptr_t VertexCount = 0x30;
         inline constexpr uintptr_t VertexPtr = 0x20;
    }

    namespace ClassDescriptor {
         inline constexpr uintptr_t ClassBase = 0x1b8;
         inline constexpr uintptr_t ClassName = 0x8;
         inline constexpr uintptr_t Creator = 0x240;
         inline constexpr uintptr_t EventDescriptors = 0x88;
         inline constexpr uintptr_t FunctionDescriptors = 0xd0;
         inline constexpr uintptr_t PropertyDescriptors = 0x40;
    }

    namespace ClickDetector {
         inline constexpr uintptr_t MaxActivationDistance = 0xd0;
         inline constexpr uintptr_t MouseIcon = 0xb0;
    }

    namespace Closure {
         inline constexpr uintptr_t isC = 0x6;
    }

    namespace Clothing {
         inline constexpr uintptr_t Color3 = 0x108;
         inline constexpr uintptr_t Template = 0xe8;
    }

    namespace ColorCorrectionEffect {
         inline constexpr uintptr_t Brightness = 0xdc;
         inline constexpr uintptr_t Contrast = 0xe4;
         inline constexpr uintptr_t Enabled = 0x98;
         inline constexpr uintptr_t TintColor = 0xd0;
    }

    namespace ColorGradingEffect {
         inline constexpr uintptr_t Enabled = 0x98;
         inline constexpr uintptr_t TonemapperPreset = 0xa0;
    }

    namespace Creator {
         inline constexpr uintptr_t HighlightSingleton = 0x6851700;
         inline constexpr uintptr_t MapEnd = 0x878e460;
         inline constexpr uintptr_t MapStart = 0x878e458;
    }

    namespace DataModel {
         inline constexpr uintptr_t CreatorId = 0x190;
         inline constexpr uintptr_t EngineContext = 0x8c8;
         inline constexpr uintptr_t GameId = 0x198;
         inline constexpr uintptr_t GameLoaded = 0x5b8;
         inline constexpr uintptr_t JobId = 0x108;
         inline constexpr uintptr_t PlaceId = 0x1a0;
         inline constexpr uintptr_t PlaceVersion = 0x1bc;
         inline constexpr uintptr_t PrimitiveCount = 0x430;
         inline constexpr uintptr_t ServerIP = 0x5a0;
         inline constexpr uintptr_t ToRenderView1 = 0x1d8;
         inline constexpr uintptr_t ToRenderView2 = 0x8;
         inline constexpr uintptr_t ToRenderView3 = 0x28;
         inline constexpr uintptr_t Workspace = 0x168;
    }

    namespace DepthOfFieldEffect {
         inline constexpr uintptr_t Enabled = 0x98;
         inline constexpr uintptr_t FarIntensity = 0xa0;
         inline constexpr uintptr_t FocusDistance = 0xa4;
         inline constexpr uintptr_t InFocusRadius = 0xa8;
         inline constexpr uintptr_t NearIntensity = 0xac;
    }

    namespace Descriptor {
         inline constexpr uintptr_t Name = 0x8;
    }

    namespace DragDetector {
         inline constexpr uintptr_t ActivatedCursorIcon = 0x188;
         inline constexpr uintptr_t CursorIcon = 0xb0;
         inline constexpr uintptr_t MaxActivationDistance = 0xd0;
         inline constexpr uintptr_t MaxDragAngle = 0x270;
         inline constexpr uintptr_t MaxDragTranslation = 0x234;
         inline constexpr uintptr_t MaxForce = 0x274;
         inline constexpr uintptr_t MaxTorque = 0x278;
         inline constexpr uintptr_t MinDragAngle = 0x27c;
         inline constexpr uintptr_t MinDragTranslation = 0x240;
         inline constexpr uintptr_t ReferenceInstance = 0x1b8;
         inline constexpr uintptr_t Responsiveness = 0x288;
    }

    namespace ESP {
         inline constexpr uintptr_t VtblISMesh = 0x70ee1a8;
         inline constexpr uintptr_t VtblITruss = 0x70cbdf0;
         inline constexpr uintptr_t VtblITruss2 = 0x7102a28;
         inline constexpr uintptr_t VtblInstanced2 = 0x721ea20;
    }

    namespace FFlags {
         inline constexpr uintptr_t List = 0x86780e8;
         inline constexpr uintptr_t ToFlag = 0x30;
         inline constexpr uintptr_t ToValue = 0x20;
    }

    namespace FakeDataModel {
         inline constexpr uintptr_t Pointer = 0x8f87688;
         inline constexpr uintptr_t RealDataModel = 0x1f8;
    }

    namespace FastCluster {
         inline constexpr uintptr_t BindingSubobject = 0x138;
         inline constexpr uintptr_t EntityBegin = 0x48;
         inline constexpr uintptr_t EntityEnd = 0x50;
         inline constexpr uintptr_t MaterialColor = 0x24;
         inline constexpr uintptr_t MaterialFillMode = 0x11;
         inline constexpr uintptr_t MaterialFlags = 0x20;
         inline constexpr uintptr_t MaterialMatFlags = 0x18;
         inline constexpr uintptr_t MaterialParam = 0x1c;
         inline constexpr uintptr_t MaterialStride = 0x88;
         inline constexpr uintptr_t Subobject = 0x90;
         inline constexpr uintptr_t TechniqueBegin = 0x0;
         inline constexpr uintptr_t TechniqueEnd = 0x8;
         inline constexpr uintptr_t VTableRva = 0x70b2d98;
         inline constexpr uintptr_t VTableRvaSub = 0x70b2c60;
    }

    namespace FastClusterBinding {
         inline constexpr uintptr_t Cluster = 0x60;
         inline constexpr uintptr_t Owner = 0x10;
         inline constexpr uintptr_t VTableRva = 0x70b4208;
    }

    namespace FastClusterEntity {
         inline constexpr uintptr_t AlphaByte = 0x14;
         inline constexpr uintptr_t BBoxMaxX = 0xa4;
         inline constexpr uintptr_t BBoxMaxY = 0xa8;
         inline constexpr uintptr_t BBoxMaxZ = 0xac;
         inline constexpr uintptr_t BBoxMinX = 0x98;
         inline constexpr uintptr_t BBoxMinY = 0x9c;
         inline constexpr uintptr_t BBoxMinZ = 0xa0;
         inline constexpr uintptr_t ContextPtr = 0x8;
         inline constexpr uintptr_t DecalMaterialPtr = 0x48;
         inline constexpr uintptr_t MaterialPtr = 0x20;
         inline constexpr uintptr_t PrimitiveIndexArrayPtr = 0x80;
         inline constexpr uintptr_t RenderQueueId = 0x10;
         inline constexpr uintptr_t TechniqueArrayPtr = 0x70;
         inline constexpr uintptr_t VTableRva = 0x7220f20;
    }

    namespace FastClusterEntity__Cluster {
         inline constexpr uintptr_t VTableRva = 0x721fc00;
    }

    namespace FileMeshData {
         inline constexpr uintptr_t AABBMax = 0x17c;
         inline constexpr uintptr_t AABBMin = 0x170;
         inline constexpr uintptr_t AabbMax = 0x17c;
         inline constexpr uintptr_t AabbMin = 0x170;
         inline constexpr uintptr_t Faces = 0x30;
         inline constexpr uintptr_t FacesEnd = 0x38;
         inline constexpr uintptr_t Vertices = 0x0;
         inline constexpr uintptr_t VerticesEnd = 0x8;
    }

    namespace Fire {
         inline constexpr uintptr_t FireProximityPrompt = 0x2fc3d70;
    }

    namespace FunctionDescriptor {
         inline constexpr uintptr_t Function = 0xb0;
    }

    namespace Functions {
         inline constexpr uintptr_t Clone = 0x1471c20;
         inline constexpr uintptr_t Delay = 0x206b100;
         inline constexpr uintptr_t Destroy = 0x1471c40;
         inline constexpr uintptr_t ElapsedTime = 0x206b820;
         inline constexpr uintptr_t FindFirstAncestorWhichIsA = 0x5b7950;
         inline constexpr uintptr_t FindFirstChildOfClass = 0x5b7b70;
         inline constexpr uintptr_t FindPartOnRay = 0xd1fe70;
         inline constexpr uintptr_t FindPartOnRayWithIgnoreList = 0xd1fef0;
         inline constexpr uintptr_t FindPartOnRayWithWhitelist = 0xd1ff80;
         inline constexpr uintptr_t FireAllClients = 0x39794a0;
         inline constexpr uintptr_t FireClient = 0x3979280;
         inline constexpr uintptr_t FireServer = 0xaf33f0;
         inline constexpr uintptr_t PluginManager = 0x206bf60;
         inline constexpr uintptr_t Print = 0x1c98240;
         inline constexpr uintptr_t RaisePropertyChanged = 0xddd500;
         inline constexpr uintptr_t Raycast = 0xd16f20;
         inline constexpr uintptr_t ScriptContextResume = 0x1fb64a0;
         inline constexpr uintptr_t SetParent = 0xce9a50;
         inline constexpr uintptr_t SetParentInternal = 0x1ce3bd0;
         inline constexpr uintptr_t Shapecast = 0xd18df0;
         inline constexpr uintptr_t Spawn = 0x206d050;
         inline constexpr uintptr_t Stats = 0x206d750;
         inline constexpr uintptr_t TaskDefer = 0x2074380;
         inline constexpr uintptr_t TaskDelay = 0x2074d60;
         inline constexpr uintptr_t TaskSpawn = 0x2074860;
         inline constexpr uintptr_t TaskWait = 0x2075060;
         inline constexpr uintptr_t UserSettings = 0x206df30;
         inline constexpr uintptr_t Version = 0x206e3a0;
         inline constexpr uintptr_t Wait = 0x206e490;
         inline constexpr uintptr_t assert = 0x23ca8b0;
         inline constexpr uintptr_t collectgarbage = 0x206a840;
         inline constexpr uintptr_t create = 0x23f7b90;
         inline constexpr uintptr_t delay = 0x206b100;
         inline constexpr uintptr_t elapsedTime = 0x206b820;
         inline constexpr uintptr_t error = 0x23c5bd0;
         inline constexpr uintptr_t finally = 0x23f9850;
         inline constexpr uintptr_t gcinfo = 0x23c8890;
         inline constexpr uintptr_t getfenv = 0x23c76d0;
         inline constexpr uintptr_t getmetatable = 0x23c6af0;
         inline constexpr uintptr_t isyieldable = 0x23f8440;
         inline constexpr uintptr_t loadstring = 0x206b8a0;
         inline constexpr uintptr_t luaD_Throw = 0x23d8300;
         inline constexpr uintptr_t luaL_argerror = 0x23835b0;
         inline constexpr uintptr_t luaL_error = 0x2384600;
         inline constexpr uintptr_t luaO_pushfstring = 0x7cf6d0;
         inline constexpr uintptr_t newproxy = 0x23cb4b0;
         inline constexpr uintptr_t next = 0x23c9de0;
         inline constexpr uintptr_t print = 0x23c5780;
         inline constexpr uintptr_t printidentity = 0x206c4a0;
         inline constexpr uintptr_t rawequal = 0x23c79b0;
         inline constexpr uintptr_t rawget = 0x23c7ac0;
         inline constexpr uintptr_t rawlen = 0x23c87f0;
         inline constexpr uintptr_t rawset = 0x23c8040;
         inline constexpr uintptr_t require = 0x206c5a0;
         inline constexpr uintptr_t running = 0x23f83d0;
         inline constexpr uintptr_t select = 0x23ca960;
         inline constexpr uintptr_t setfenv = 0x23c7790;
         inline constexpr uintptr_t setmetatable = 0x23c6c70;
         inline constexpr uintptr_t settings = 0x206cb70;
         inline constexpr uintptr_t spawn = 0x206d050;
         inline constexpr uintptr_t stats = 0x206d750;
         inline constexpr uintptr_t status = 0x23f69e0;
         inline constexpr uintptr_t tick = 0x206dcc0;
         inline constexpr uintptr_t time = 0x206dd40;
         inline constexpr uintptr_t tonumber = 0x23c5840;
         inline constexpr uintptr_t tostring = 0x23cb450;
         inline constexpr uintptr_t type = 0x23c88b0;
         inline constexpr uintptr_t typeof = 0x23c9360;
         inline constexpr uintptr_t version = 0x206e3a0;
         inline constexpr uintptr_t wait = 0x206e490;
         inline constexpr uintptr_t warn = 0x206e670;
         inline constexpr uintptr_t wrap = 0x23f8100;
         inline constexpr uintptr_t yield = 0x23f8370;
    }

    namespace GCObject {
         inline constexpr uintptr_t FIXEDBIT = 0x3;
         inline constexpr uintptr_t gclist = 0x8;
         inline constexpr uintptr_t marked = 0x0;
         inline constexpr uintptr_t memcat = 0x2;
         inline constexpr uintptr_t tt = 0x1;
    }

    namespace GeometryD3D11 {
         inline constexpr uintptr_t VTableRva = 0x704e800;
    }

    namespace GuiBase2D {
         inline constexpr uintptr_t AbsolutePosition = 0xf0;
         inline constexpr uintptr_t AbsoluteRotation = 0xd0;
         inline constexpr uintptr_t AbsoluteSize = 0xfc;
    }

    namespace GuiObject {
         inline constexpr uintptr_t Active = 0x340;
         inline constexpr uintptr_t AnchorPoint = 0x2f0;
         inline constexpr uintptr_t AutomaticSize = 0x2f8;
         inline constexpr uintptr_t BackgroundColor3 = 0x2d8;
         inline constexpr uintptr_t BackgroundTransparency = 0x2fc;
         inline constexpr uintptr_t BorderColor3 = 0x2e4;
         inline constexpr uintptr_t BorderMode = 0x300;
         inline constexpr uintptr_t BorderSizePixel = 0x304;
         inline constexpr uintptr_t ClipsDescendants = 0x341;
         inline constexpr uintptr_t GuiState = 0x310;
         inline constexpr uintptr_t Image = 0x670;
         inline constexpr uintptr_t Interactable = 0x343;
         inline constexpr uintptr_t LayoutOrder = 0x314;
         inline constexpr uintptr_t Position = 0x2a8;
         inline constexpr uintptr_t RichText = 0x7c8;
         inline constexpr uintptr_t Rotation = 0xd0;
         inline constexpr uintptr_t ScreenGui_Enabled = 0x260;
         inline constexpr uintptr_t Selectable = 0x344;
         inline constexpr uintptr_t SelectionOrder = 0x330;
         inline constexpr uintptr_t Size = 0x2c8;
         inline constexpr uintptr_t SizeConstraint = 0x338;
         inline constexpr uintptr_t Text = 0xa30;
         inline constexpr uintptr_t TextColor3 = 0xae0;
         inline constexpr uintptr_t Visible = 0x345;
         inline constexpr uintptr_t ZIndex = 0x33c;
    }

    namespace HandleAdornment {
         inline constexpr uintptr_t CFrame = 0x100;
    }

    namespace Highlight {
         inline constexpr uintptr_t Adornee = 0x60;
         inline constexpr uintptr_t DepthMode = 0xc8;
         inline constexpr uintptr_t Enabled = 0xdc;
         inline constexpr uintptr_t FillColor = 0xb0;
         inline constexpr uintptr_t FillTransparency = 0xcc;
         inline constexpr uintptr_t OutlineColor = 0xbc;
         inline constexpr uintptr_t OutlineTransparency = 0xd4;
         inline constexpr uintptr_t SetAdorneeRva = 0x7d7f40;
         inline constexpr uintptr_t SetArchivableRva = 0x2de33f0;
         inline constexpr uintptr_t SetAttributesReplicateRva = 0x2de3530;
         inline constexpr uintptr_t SetAttributesSerializeRva = 0x2de3840;
         inline constexpr uintptr_t SetCapabilitiesRva = 0x2de4e50;
         inline constexpr uintptr_t SetDefinesCapabilitiesRva = 0x2de4c40;
         inline constexpr uintptr_t SetEnabledRva = 0xbea060;
         inline constexpr uintptr_t SetFillColorRva = 0xbea150;
         inline constexpr uintptr_t SetFillTransparencyRva = 0xbea270;
         inline constexpr uintptr_t SetHistoryIdRva = 0x2de3db0;
         inline constexpr uintptr_t SetLineThicknessRva = 0xbea370;
         inline constexpr uintptr_t SetNameRva = 0x2de3ec0;
         inline constexpr uintptr_t SetOutlineColorRva = 0xbea460;
         inline constexpr uintptr_t SetOutlineTransparencyRva = 0xbea580;
         inline constexpr uintptr_t SetParentRva = 0x7d40d0;
         inline constexpr uintptr_t SetRobloxLockedRva = 0x2de4190;
         inline constexpr uintptr_t SetSandboxedRva = 0x2de4f40;
         inline constexpr uintptr_t SetSerializedOverridesRva = 0x2de3a00;
         inline constexpr uintptr_t SetSourceAssetIdRva = 0x2de41f0;
         inline constexpr uintptr_t SetTagsRva = 0x2de4330;
         inline constexpr uintptr_t SetUniqueIdRva = 0x2de49b0;
         inline constexpr uintptr_t SetarchivableRva = 0x2de33f0;
         inline constexpr uintptr_t SetnumExpectedDirectChildrenRva = 0x2de4b10;
         inline constexpr uintptr_t VTableRva = 0x7246148;
    }

    namespace HighlightProp {
         inline constexpr uintptr_t VTableRva = 0x70b7a38;
    }

    namespace HopperBin {
         inline constexpr uintptr_t BinType = 0x458;
    }

    namespace Humanoid {
         inline constexpr uintptr_t AutoJumpEnabled = 0x1cc;
         inline constexpr uintptr_t AutoRotate = 0x1cd;
         inline constexpr uintptr_t AutomaticScalingEnabled = 0x1ce;
         inline constexpr uintptr_t BreakJointsOnDeath = 0x1d0;
         inline constexpr uintptr_t CameraOffset = 0x110;
         inline constexpr uintptr_t DisplayDistanceType = 0x174;
         inline constexpr uintptr_t DisplayName = 0xa0;
         inline constexpr uintptr_t EvaluateStateMachine = 0x1d1;
         inline constexpr uintptr_t FloorMaterial = 0x178;
         inline constexpr uintptr_t Health = 0x184;
         inline constexpr uintptr_t HealthDisplayDistance = 0x17c;
         inline constexpr uintptr_t HealthDisplayType = 0x180;
         inline constexpr uintptr_t HipHeight = 0x188;
         inline constexpr uintptr_t HumanoidRootPart = 0x460;
         inline constexpr uintptr_t HumanoidState = 0x8a8;
         inline constexpr uintptr_t HumanoidStateID = 0x20;
         inline constexpr uintptr_t IsWalking = 0xa3e;
         inline constexpr uintptr_t Jump = 0x1d4;
         inline constexpr uintptr_t JumpHeight = 0x198;
         inline constexpr uintptr_t JumpPower = 0x19c;
         inline constexpr uintptr_t MaxHealth = 0x1a0;
         inline constexpr uintptr_t MaxSlopeAngle = 0x1a4;
         inline constexpr uintptr_t MoveDirection = 0x134;
         inline constexpr uintptr_t MoveToPart = 0x100;
         inline constexpr uintptr_t MoveToPoint = 0x158;
         inline constexpr uintptr_t NameDisplayDistance = 0x1a8;
         inline constexpr uintptr_t NameOcclusion = 0x1ac;
         inline constexpr uintptr_t PlatformStand = 0x1d5;
         inline constexpr uintptr_t PlatformStatePointer = 0x330;
         inline constexpr uintptr_t RequiresNeck = 0x1d6;
         inline constexpr uintptr_t RigType = 0x1b8;
         inline constexpr uintptr_t SeatPart = 0xf0;
         inline constexpr uintptr_t Sit = 0x1d7;
         inline constexpr uintptr_t TargetPoint = 0x140;
         inline constexpr uintptr_t UseJumpPower = 0x1d9;
         inline constexpr uintptr_t WalkSpeed = 0x1c8;
         inline constexpr uintptr_t WalkSpeedCheck = 0x39c;
         inline constexpr uintptr_t WalkTimer = 0x3e8;
         inline constexpr uintptr_t WalkToPoint = 0x158;
         inline constexpr uintptr_t Walkspeed = 0x1c8;
         inline constexpr uintptr_t WalkspeedCheck = 0x39c;
    }

    namespace ICreator {
         inline constexpr uintptr_t Create = 0x0;
    }

    namespace InputObject {
         inline constexpr uintptr_t MousePosition = 0xd4;
    }

    namespace Instance {
         inline constexpr uintptr_t AttributeContainer = 0x40;
         inline constexpr uintptr_t AttributeList = 0x10;
         inline constexpr uintptr_t AttributeToNext = 0x58;
         inline constexpr uintptr_t AttributeToValue = 0x18;
         inline constexpr uintptr_t ChildrenEnd = 0x8;
         inline constexpr uintptr_t ChildrenStart = 0x70;
         inline constexpr uintptr_t ChildrenStride = 0x10;
         inline constexpr uintptr_t ClassBase = 0x1b8;
         inline constexpr uintptr_t ClassDescriptor = 0x18;
         inline constexpr uintptr_t ClassName = 0x8;
         inline constexpr uintptr_t ComponentMap = 0x38;
         inline constexpr uintptr_t CreatorMap = 0x878e458;
         inline constexpr uintptr_t Creator_create = 0x0;
         inline constexpr uintptr_t Creator_isCreatable = 0x10;
         inline constexpr uintptr_t Ctrl = 0x10;
         inline constexpr uintptr_t Destroy = 0x1471c40;
         inline constexpr uintptr_t Name = 0x0;
         inline constexpr uintptr_t NameContainer = 0x68;
         inline constexpr uintptr_t Parent = 0x60;
         inline constexpr uintptr_t SetParent = 0xc9b370;
         inline constexpr uintptr_t This = 0x8;
         inline constexpr uintptr_t WhJobNopSlot = 0x10;
    }

    namespace InstancedBinding {
         inline constexpr uintptr_t Entity = 0x70;
         inline constexpr uintptr_t Part = 0x10;
         inline constexpr uintptr_t SpecialMeshVTableRva = 0x70b03f0;
         inline constexpr uintptr_t VTableRva = 0x70b0138;
    }

    namespace InstancedEntity {
         inline constexpr uintptr_t Bindings = 0xd0;
         inline constexpr uintptr_t BindingsEnd = 0xd8;
         inline constexpr uintptr_t MeshResource = 0x98;
         inline constexpr uintptr_t VTableRva = 0x70b0270;
    }

    namespace Internal {
         inline constexpr uintptr_t AllocationSequence__Clear = 0x7689bf8;
         inline constexpr uintptr_t BaseClient__ClientConnectThread = 0x76f4408;
         inline constexpr uintptr_t CurveAnimation__Evaluate = 0x73a8690;
         inline constexpr uintptr_t DFFlag = 0x75a4fe8;
         inline constexpr uintptr_t DFInt = 0x75a4ff0;
         inline constexpr uintptr_t DFLog = 0x75a4ff8;
         inline constexpr uintptr_t DFString = 0x737d128;
         inline constexpr uintptr_t IDirectInputDevice8__Acquire = 0x76e2210;
         inline constexpr uintptr_t IDirectInputDevice8__CreateEffect = 0x76e2118;
         inline constexpr uintptr_t IDirectInputDevice8__GetCapabilities = 0x76e2230;
         inline constexpr uintptr_t IDirectInputDevice8__SetCooperativeLevel = 0x76e2008;
         inline constexpr uintptr_t IDirectInputDevice8__SetDataFormat = 0x76e2258;
         inline constexpr uintptr_t IDirectInputDevice8__SetParameters = 0x76e22a0;
         inline constexpr uintptr_t IDirectInputDevice8__SetProperty = 0x76e21c8;
         inline constexpr uintptr_t IDirectInputDevice8__Start = 0x76e2280;
         inline constexpr uintptr_t IDirectInputDevice8__Unacquire = 0x76e21f0;
         inline constexpr uintptr_t IDirectInput__CreateDevice = 0x76e2038;
         inline constexpr uintptr_t IDirectInput__Initialize = 0x76e2080;
         inline constexpr uintptr_t IO__Request = 0x7489d28;
         inline constexpr uintptr_t PrimalSolverContext__PrimalSolverContext = 0x7643ad8;
         inline constexpr uintptr_t Primal__BuildEquationsTerm = 0x7644c78;
         inline constexpr uintptr_t Primal__ConstraintAssembleTerm = 0x7644c58;
         inline constexpr uintptr_t Primal__DualUpdateTerm = 0x7644c98;
         inline constexpr uintptr_t Primal__InitializeNewtonIteration = 0x7645810;
         inline constexpr uintptr_t Primal__NewtonIterationApplyAero = 0x7645838;
         inline constexpr uintptr_t Primal__StoreOutput = 0x76462e8;
         inline constexpr uintptr_t Primal__StoreOutputForConstraints = 0x76462c0;
         inline constexpr uintptr_t Primal__StoreOutputForSimBodies = 0x7646300;
         inline constexpr uintptr_t RBXMAINWND_4DAAC10B_9C9A_4471_9218_07310329FD0D = 0x72eab50;
         inline constexpr uintptr_t RBXScriptConnection = 0x73ed720;
         inline constexpr uintptr_t RBXScriptSignal = 0x73edd08;
         inline constexpr uintptr_t RBXTRANSPORT_POST_RECEIVE = 0x7568b28;
         inline constexpr uintptr_t RBXTRANSPORT_PRE_SEND = 0x7568ad0;
         inline constexpr uintptr_t RBX__Graphics__Device__checkThreading = 0x7466d18;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__findBlock = 0x7550e50;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__mergeRenderQueue = 0x75509b8;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__processPendingBlock = 0x7550bc8;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__removeDrawBlock = 0x7550d88;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__removeDynamicObject = 0x7550c88;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__replaceDrawBlock = 0x7550f18;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__updateDynamicObjectList = 0x7550c00;
         inline constexpr uintptr_t RBX__Graphics__DispatchScene__updateLiveBlockBounds = 0x7550cc0;
         inline constexpr uintptr_t RBX__Graphics__OctreeItemSet__getItemPlace = 0x7606dc8;
         inline constexpr uintptr_t RBX__Graphics__OctreeItemSet__insert = 0x7606e38;
         inline constexpr uintptr_t RBX__Graphics__Octree__allocOctreeNode = 0x7606b98;
         inline constexpr uintptr_t RBX__Graphics__Octree__freeOctreeNode = 0x7606ae8;
         inline constexpr uintptr_t RBX__Graphics__Octree__growNodeItemCount = 0x7606cf8;
         inline constexpr uintptr_t RBX__Graphics__Octree__maintenance = 0x7606f00;
         inline constexpr uintptr_t RBX__Graphics__Octree__maintenance_increaseRootExtent = 0x7606c18;
         inline constexpr uintptr_t RBX__Graphics__Octree__removeItemFromNode = 0x7606c98;
         inline constexpr uintptr_t RBX__Graphics__Octree__splitOctreeNode = 0x7606a58;
         inline constexpr uintptr_t RBX__Graphics__Octree__update = 0x7606d80;
         inline constexpr uintptr_t RBX__Graphics__Shadows__ShadowObjectSpotNew__markAllFrustumsAsCached = 0x755dda0;
         inline constexpr uintptr_t RBX__IMessageBus = 0x7385008;
         inline constexpr uintptr_t RBX__Time__sleep = 0x760ce30;
         inline constexpr uintptr_t RBX__worker_thread = 0x748a218;
         inline constexpr uintptr_t RakNet__RecvFromLoop = 0x7472378;
         inline constexpr uintptr_t RakNet__UpdateNetworkLoop = 0x7472390;
         inline constexpr uintptr_t RakPeer__HandleActiveSystemList = 0x7472538;
         inline constexpr uintptr_t RakPeer__ProcessNetworkPacket = 0x7472518;
         inline constexpr uintptr_t SFFlag = 0x75a5000;
         inline constexpr uintptr_t SceneUpdater__UpdatePrepare = 0x754d8c8;
         inline constexpr uintptr_t SharedTable__Next = 0x73eabe8;
         inline constexpr uintptr_t TS__ArbiterStep = 0x7482fa8;
         inline constexpr uintptr_t TS__CV = 0x7483520;
         inline constexpr uintptr_t TS__CycleResumedCondition = 0x74833a8;
         inline constexpr uintptr_t TS__CycleStartedCondition = 0x74833e0;
         inline constexpr uintptr_t TS__GC = 0x74834e0;
         inline constexpr uintptr_t TS__InFlightCondition = 0x7483508;
         inline constexpr uintptr_t TS__JobCondition = 0x748a188;
         inline constexpr uintptr_t TS__JobStep = 0x748ac08;
         inline constexpr uintptr_t TS__JobWait = 0x748abf8;
         inline constexpr uintptr_t TS__Reschedule = 0x7483400;
         inline constexpr uintptr_t TS__RescheduleMutex = 0x74833c8;
         inline constexpr uintptr_t TS__Step = 0x74834f8;
         inline constexpr uintptr_t TextureManager__PreloadTexture = 0x7547ec8;
         inline constexpr uintptr_t Thread__BlockingCall = 0x7677fa0;
         inline constexpr uintptr_t Thread__Dispatch = 0x7677f10;
         inline constexpr uintptr_t WeakThreadRef__Node = 0x73ed318;
         inline constexpr uintptr_t lua_app_datamodel_teardown = 0x757f098;
         inline constexpr uintptr_t lua_app_starter_script_requires = 0x757f830;
         inline constexpr uintptr_t lua_app_starter_script_requires_begin = 0x757f850;
         inline constexpr uintptr_t lua_app_starter_script_requires_end = 0x757f878;
         inline constexpr uintptr_t lua_container_init = 0x757f988;
         inline constexpr uintptr_t lua_exception__error_in_error_handling = 0x7410538;
         inline constexpr uintptr_t lua_exception__not_enough_memory = 0x7410560;
         inline constexpr uintptr_t lua_exception__runtime_error = 0x7410518;
         inline constexpr uintptr_t lua_exception__syntax_error = 0x74104f8;
         inline constexpr uintptr_t lua_exception__unexpected_exception_status = 0x74105a0;
         inline constexpr uintptr_t lua_parse_response_homepage = 0x757f9c0;
         inline constexpr uintptr_t lua_render_homepage = 0x757f9f8;
         inline constexpr uintptr_t lua_vm_init = 0x757f820;
         inline constexpr uintptr_t luau_api_error = 0x7646e98;
         inline constexpr uintptr_t luau_api_method_name = 0x75bd4b8;
         inline constexpr uintptr_t luau_api_tracer = 0x7646d90;
    }

    namespace JointInstance {
         inline constexpr uintptr_t DescriptorBoundSetter = 0x78;
         inline constexpr uintptr_t Part0 = 0x100;
         inline constexpr uintptr_t Part1 = 0x110;
    }

    namespace LRUHolder {
         inline constexpr uintptr_t MemEnforcedLRUCache = 0x20;
    }

    namespace LRUNode {
         inline constexpr uintptr_t AssetID = 0x10;
         inline constexpr uintptr_t CachedItem = 0x38;
         inline constexpr uintptr_t Key = 0x10;
         inline constexpr uintptr_t MeshId = 0x10;
         inline constexpr uintptr_t Next = 0x0;
    }

    namespace Legacy {
         inline constexpr uintptr_t FakeDataModelPointer = 0x8e16368;
         inline constexpr uintptr_t VisualEnginePointer = 0x8896b98;
    }

    namespace Lighting {
         inline constexpr uintptr_t Ambient = 0xb8;
         inline constexpr uintptr_t Atmosphere = 0x1c8;
         inline constexpr uintptr_t Brightness = 0x100;
         inline constexpr uintptr_t ClockTime = 0xb0;
         inline constexpr uintptr_t ColorShift_Bottom = 0xc4;
         inline constexpr uintptr_t ColorShift_Top = 0xd0;
         inline constexpr uintptr_t EnvironmentDiffuseScale = 0x104;
         inline constexpr uintptr_t EnvironmentSpecularScale = 0x108;
         inline constexpr uintptr_t ExposureCompensation = 0x10c;
         inline constexpr uintptr_t FogColor = 0xdc;
         inline constexpr uintptr_t FogEnd = 0x114;
         inline constexpr uintptr_t FogStart = 0x118;
         inline constexpr uintptr_t GeographicLatitude = 0x11c;
         inline constexpr uintptr_t GlobalShadows = 0x130;
         inline constexpr uintptr_t GradientBottom = 0x180;
         inline constexpr uintptr_t GradientTop = 0x140;
         inline constexpr uintptr_t LightColor = 0x14c;
         inline constexpr uintptr_t LightDirection = 0x158;
         inline constexpr uintptr_t MoonPosition = 0x174;
         inline constexpr uintptr_t OutdoorAmbient = 0xe8;
         inline constexpr uintptr_t Outlines = 0x131;
         inline constexpr uintptr_t ShadowSoftness = 0x8e;
         inline constexpr uintptr_t Sky = 0x1b8;
         inline constexpr uintptr_t Source = 0x164;
         inline constexpr uintptr_t SunPosition = 0x168;
    }

    namespace LightingParameters {
         inline constexpr uintptr_t GeographicLatitude = 0x11c;
         inline constexpr uintptr_t LightColor = 0x14c;
         inline constexpr uintptr_t LightDirection = 0x158;
         inline constexpr uintptr_t SkyAmbient = 0x140;
         inline constexpr uintptr_t SkyAmbient2 = 0x120;
         inline constexpr uintptr_t Source = 0x164;
         inline constexpr uintptr_t TrueMoonPosition = 0x174;
         inline constexpr uintptr_t TrueSunPosition = 0x168;
    }

    namespace LinearVelocity {
         inline constexpr uintptr_t VectorVelocity = 0x22c;
    }

    namespace LocalScript {
         inline constexpr uintptr_t ByteCode = 0x98;
         inline constexpr uintptr_t Bytecode = 0x98;
         inline constexpr uintptr_t GUID = 0xb8;
         inline constexpr uintptr_t Hash = 0x188;
    }

    namespace LruHolder {
         inline constexpr uintptr_t MemEnforcedLRUCache = 0x20;
    }

    namespace LruNode {
         inline constexpr uintptr_t CachedItem = 0x38;
         inline constexpr uintptr_t MeshId = 0x10;
         inline constexpr uintptr_t Next = 0x0;
    }

    namespace LuaObject {
         inline constexpr uintptr_t marked = 0x0;
         inline constexpr uintptr_t tt = 0x1;
    }

    namespace LuaRaycastParams {
         inline constexpr uintptr_t BruteForceAllSlow = 0x11;
         inline constexpr uintptr_t CollisionGroup = 0x28;
         inline constexpr uintptr_t FilterType = 0x14;
         inline constexpr uintptr_t IgnoreWater = 0x10;
         inline constexpr uintptr_t RespectCanCollide = 0x12;
         inline constexpr uintptr_t Size = 0x30;
    }

    namespace LuaState {
         inline constexpr uintptr_t TypeTag = 0x0;
         inline constexpr uintptr_t lua_getfield = 0x23a8d90;
         inline constexpr uintptr_t lua_pushstring = 0x23c5bd0;
         inline constexpr uintptr_t lua_setfield = 0x1e3f460;
    }

    namespace LuaVM {
         inline constexpr uintptr_t SetGC = 0x8;
         inline constexpr uintptr_t collectgarbage = 0x41d82a0;
         inline constexpr uintptr_t lua_gc = 0x2569bb0;
    }

    namespace Luau {
         inline constexpr uintptr_t require_impl = 0x206c5a0;
    }

    namespace LuauGlobal {
         inline constexpr uintptr_t GCthreshold = 0x40;
         inline constexpr uintptr_t currentwhite = 0x44;
         inline constexpr uintptr_t dummynode = 0x6858f30;
         inline constexpr uintptr_t freegcopages = 0x1e8;
         inline constexpr uintptr_t freepages = 0x80;
         inline constexpr uintptr_t gcopages = 0x328;
         inline constexpr uintptr_t gcopages_large = 0x328;
         inline constexpr uintptr_t gcpause = 0x45;
         inline constexpr uintptr_t gcstate = 0x46;
         inline constexpr uintptr_t gcstepmul = 0x3c;
         inline constexpr uintptr_t gcstepsize = 0x40;
         inline constexpr uintptr_t gray = 0x20;
         inline constexpr uintptr_t grayagain = 0x30;
         inline constexpr uintptr_t mainthread = 0x70;
         inline constexpr uintptr_t memcatsizes = 0x3848;
         inline constexpr uintptr_t page_next_all = 0x8;
         inline constexpr uintptr_t page_next_free = 0x18;
         inline constexpr uintptr_t strt_hash = 0x58;
         inline constexpr uintptr_t strt_seed = 0x60;
         inline constexpr uintptr_t strt_shift = 0x54;
         inline constexpr uintptr_t strt_size = 0x50;
         inline constexpr uintptr_t totalbytes = 0x8;
    }

    namespace LuauObject {
         inline constexpr uintptr_t marked = 0x0;
         inline constexpr uintptr_t memcat = 0x2;
         inline constexpr uintptr_t node_key = 0x10;
         inline constexpr uintptr_t node_keytt = 0x1c;
         inline constexpr uintptr_t node_size = 0x20;
         inline constexpr uintptr_t page_block = 0x24;
         inline constexpr uintptr_t page_data = 0x40;
         inline constexpr uintptr_t page_next = 0x8;
         inline constexpr uintptr_t page_size = 0x20;
         inline constexpr uintptr_t string_data = 0x18;
         inline constexpr uintptr_t string_len = 0x14;
         inline constexpr uintptr_t table_array = 0x28;
         inline constexpr uintptr_t table_gclist = 0x20;
         inline constexpr uintptr_t table_lsz = 0x4;
         inline constexpr uintptr_t table_mask = 0x7;
         inline constexpr uintptr_t table_node = 0x18;
         inline constexpr uintptr_t table_sizearray = 0x8;
         inline constexpr uintptr_t tt = 0x0;
         inline constexpr uintptr_t tv_tt = 0xc;
    }

    namespace MaterialColors {
         inline constexpr uintptr_t Asphalt = 0x30;
         inline constexpr uintptr_t Basalt = 0x27;
         inline constexpr uintptr_t Brick = 0xf;
         inline constexpr uintptr_t Cobblestone = 0x33;
         inline constexpr uintptr_t Concrete = 0xc;
         inline constexpr uintptr_t CrackedLava = 0x2d;
         inline constexpr uintptr_t Glacier = 0x1b;
         inline constexpr uintptr_t Grass = 0x6;
         inline constexpr uintptr_t Ground = 0x2a;
         inline constexpr uintptr_t Ice = 0x36;
         inline constexpr uintptr_t LeafyGrass = 0x39;
         inline constexpr uintptr_t Limestone = 0x3f;
         inline constexpr uintptr_t Mud = 0x24;
         inline constexpr uintptr_t Pavement = 0x42;
         inline constexpr uintptr_t Rock = 0x18;
         inline constexpr uintptr_t Salt = 0x3c;
         inline constexpr uintptr_t Sand = 0x12;
         inline constexpr uintptr_t Sandstone = 0x21;
         inline constexpr uintptr_t Slate = 0x9;
         inline constexpr uintptr_t Snow = 0x1e;
         inline constexpr uintptr_t WoodPlanks = 0x15;
    }

    namespace MaterialLayer {
         inline constexpr uintptr_t ColorData = 0x24;
         inline constexpr uintptr_t FillModeByte = 0x11;
         inline constexpr uintptr_t Flags2 = 0x20;
         inline constexpr uintptr_t MatFlags = 0x18;
         inline constexpr uintptr_t Param = 0x1c;
         inline constexpr uintptr_t Stride = 0x88;
    }

    namespace MemEnforcedLRUCache {
         inline constexpr uintptr_t Head = 0x8;
    }

    namespace MeshContentProvider {
         inline constexpr uintptr_t AssetID = 0x10;
         inline constexpr uintptr_t LRUHolder = 0xc0;
         inline constexpr uintptr_t LruHolder = 0xc0;
    }

    namespace MeshData {
         inline constexpr uintptr_t FaceEnd = 0x38;
         inline constexpr uintptr_t FaceStart = 0x30;
         inline constexpr uintptr_t VertexEnd = 0x8;
         inline constexpr uintptr_t VertexStart = 0x0;
    }

    namespace MeshPart {
         inline constexpr uintptr_t MeshContent = 0x2f8;
         inline constexpr uintptr_t MeshId = 0x310;
         inline constexpr uintptr_t MeshSize = 0x210;
         inline constexpr uintptr_t Texture = 0x328;
         inline constexpr uintptr_t TextureId = 0x340;
    }

    namespace MeshResource {
         inline constexpr uintptr_t RangeStride = 0x28;
         inline constexpr uintptr_t Ranges = 0xd0;
         inline constexpr uintptr_t VTableRva = 0x70af6c8;
    }

    namespace Misc {
         inline constexpr uintptr_t Adornee = 0xd8;
         inline constexpr uintptr_t AnimationId = 0xa8;
         inline constexpr uintptr_t StringLength = 0x10;
         inline constexpr uintptr_t Value = 0xa0;
    }

    namespace Model {
         inline constexpr uintptr_t PrimaryPart = 0x248;
         inline constexpr uintptr_t Scale = 0x134;
    }

    namespace ModuleScript {
         inline constexpr uintptr_t ByteCode = 0x98;
         inline constexpr uintptr_t Bytecode = 0x98;
         inline constexpr uintptr_t GUID = 0xb8;
         inline constexpr uintptr_t Hash = 0x188;
    }

    namespace MouseService {
         inline constexpr uintptr_t InputObject = 0xe8;
         inline constexpr uintptr_t InputObject2 = 0x100;
         inline constexpr uintptr_t MousePosition = 0xd4;
         inline constexpr uintptr_t SensitivityPointer = 0x1b0;
    }

    namespace Movement {
         inline constexpr uintptr_t PrimitiveRenderPosition = 0xe4;
    }

    namespace Movement__Instance {
         inline constexpr uintptr_t VTableRva = 0x7193ff8;
    }

    namespace Movement__InstancedEntity2 {
         inline constexpr uintptr_t VTableRva = 0x721ecb0;
    }

    namespace ParticleEmitter {
         inline constexpr uintptr_t Acceleration = 0x1c8;
         inline constexpr uintptr_t Brightness = 0x204;
         inline constexpr uintptr_t Drag = 0x208;
         inline constexpr uintptr_t Lifetime = 0x1dc;
         inline constexpr uintptr_t LightEmission = 0x220;
         inline constexpr uintptr_t LightInfluence = 0x224;
         inline constexpr uintptr_t Rate = 0x230;
         inline constexpr uintptr_t RotSpeed = 0x1e4;
         inline constexpr uintptr_t Rotation = 0x1ec;
         inline constexpr uintptr_t Speed = 0x1f4;
         inline constexpr uintptr_t SpreadAngle = 0x1fc;
         inline constexpr uintptr_t Texture = 0x1a8;
         inline constexpr uintptr_t TimeScale = 0x244;
         inline constexpr uintptr_t VelocityInheritance = 0x248;
         inline constexpr uintptr_t ZOffset = 0x24c;
    }

    namespace Player {
         inline constexpr uintptr_t AccountAge = 0x384;
         inline constexpr uintptr_t CameraMode = 0x378;
         inline constexpr uintptr_t Character = 0x2c0;
         inline constexpr uintptr_t DisplayName = 0x120;
         inline constexpr uintptr_t HealthDisplayDistance = 0x3c0;
         inline constexpr uintptr_t LocalPlayer = 0x118;
         inline constexpr uintptr_t LocaleId = 0x760;
         inline constexpr uintptr_t MaxZoomDistance = 0x370;
         inline constexpr uintptr_t MinZoomDistance = 0x374;
         inline constexpr uintptr_t ModelInstance = 0x2a0;
         inline constexpr uintptr_t Mouse = 0x1278;
         inline constexpr uintptr_t NameDisplayDistance = 0x3d0;
         inline constexpr uintptr_t Team = 0x300;
         inline constexpr uintptr_t TeamColor = 0x3b8;
         inline constexpr uintptr_t UserId = 0xb8;
    }

    namespace PlayerConfigurer {
         inline constexpr uintptr_t Pointer = 0x0;
    }

    namespace PlayerMouse {
         inline constexpr uintptr_t Icon = 0xb0;
         inline constexpr uintptr_t Workspace = 0x138;
    }

    namespace Players {
         inline constexpr uintptr_t LocalPlayer = 0x118;
    }

    namespace PreRenderJob {
         inline constexpr uintptr_t DataModel = 0x460;
         inline constexpr uintptr_t FakeDataModel = 0x198;
         inline constexpr uintptr_t RealDataModel = 0x460;
         inline constexpr uintptr_t RenderView = 0x1c8;
    }

    namespace Primitive {
         inline constexpr uintptr_t AssemblyAngularVelocity = 0xec;
         inline constexpr uintptr_t AssemblyLinearVelocity = 0xe0;
         inline constexpr uintptr_t CFrame = 0xb0;
         inline constexpr uintptr_t Flags = 0x1be;
         inline constexpr uintptr_t Material = 0x256;
         inline constexpr uintptr_t Orientation = 0xb0;
         inline constexpr uintptr_t Owner = 0x220;
         inline constexpr uintptr_t Part = 0x220;
         inline constexpr uintptr_t Position = 0xd4;
         inline constexpr uintptr_t PrimitiveFlags = 0x1be;
         inline constexpr uintptr_t Rotation = 0xb0;
         inline constexpr uintptr_t Size = 0x1c4;
         inline constexpr uintptr_t Validate = 0x6;
    }

    namespace PrimitiveFlags {
         inline constexpr uintptr_t Anchored = 0x2;
         inline constexpr uintptr_t CanCollide = 0x8;
         inline constexpr uintptr_t CanQuery = 0x20;
         inline constexpr uintptr_t CanTouch = 0x10;
    }

    namespace PropertyDescriptor {
         inline constexpr uintptr_t GetSetImpl = 0xb8;
         inline constexpr uintptr_t TType = 0x70;
    }

    namespace ProximityPrompt {
         inline constexpr uintptr_t ActionText = 0x98;
         inline constexpr uintptr_t Enabled = 0x11e;
         inline constexpr uintptr_t GamepadKeyCode = 0x104;
         inline constexpr uintptr_t HoldDuration = 0x108;
         inline constexpr uintptr_t KeyCode = 0x10c;
         inline constexpr uintptr_t KeyboardKeyCode = 0x10c;
         inline constexpr uintptr_t MaxActivationDistance = 0x110;
         inline constexpr uintptr_t ObjectText = 0xb8;
         inline constexpr uintptr_t RequiresLineOfSight = 0x11f;
    }

    namespace Raycast {
         inline constexpr uintptr_t RaycastBoundFn = 0xb0;
         inline constexpr uintptr_t RaycastDescriptorRva = 0x858fbe0;
    }

    namespace RaycastResult {
         inline constexpr uintptr_t Distance = 0x24;
         inline constexpr uintptr_t Hit = 0x38;
         inline constexpr uintptr_t Instance = 0x28;
         inline constexpr uintptr_t Material = 0x20;
         inline constexpr uintptr_t Normal = 0x10;
         inline constexpr uintptr_t Position = 0x0;
         inline constexpr uintptr_t Size = 0x40;
    }

    namespace Reflection {
         inline constexpr uintptr_t AccessorGet = 0x18;
         inline constexpr uintptr_t AccessorSet = 0x20;
         inline constexpr uintptr_t BoundFn = 0xb0;
         inline constexpr uintptr_t ClassBase = 0x1b8;
         inline constexpr uintptr_t ClassDescCreatable = 0x240;
         inline constexpr uintptr_t ClassDescFlags = 0x1bc;
         inline constexpr uintptr_t CreatorTable = 0x878e458;
         inline constexpr uintptr_t DescName = 0x8;
         inline constexpr uintptr_t DescOwner = 0x30;
         inline constexpr uintptr_t EntryValue = 0x8;
         inline constexpr uintptr_t FuncAdjust = 0xb8;
         inline constexpr uintptr_t NameTable = 0x50;
         inline constexpr uintptr_t PropAccessor = 0xb0;
         inline constexpr uintptr_t PropAccessorAlt = 0xb8;
         inline constexpr uintptr_t TableEmpty = 0x20;
         inline constexpr uintptr_t TableEnd = 0x8;
         inline constexpr uintptr_t TableStart = 0x0;
         inline constexpr uintptr_t TableStride = 0x10;
    }

    namespace RenderJob {
         inline constexpr uintptr_t DataModel = 0x560;
         inline constexpr uintptr_t FakeDataModel = 0x198;
         inline constexpr uintptr_t FrameDt = 0x80;
         inline constexpr uintptr_t FrameDtAlt = 0x78;
         inline constexpr uintptr_t RealDataModel = 0x560;
         inline constexpr uintptr_t RenderView = 0x1e0;
    }

    namespace RenderQueue {
         inline constexpr uintptr_t AlwaysOnTop = 0xd;
         inline constexpr uintptr_t AlwaysOnTopAdorns = 0xe;
         inline constexpr uintptr_t Decals = 0x2;
         inline constexpr uintptr_t Glass = 0x8;
         inline constexpr uintptr_t GlassTint = 0x7;
         inline constexpr uintptr_t OnTopReadOnlyDepth = 0xc;
         inline constexpr uintptr_t OnTopWithDepth = 0xb;
         inline constexpr uintptr_t Opaque = 0x0;
         inline constexpr uintptr_t OpaqueAdorns = 0x4;
         inline constexpr uintptr_t OpaqueCasters = 0x3;
         inline constexpr uintptr_t OpaqueWithAlpha = 0x5;
         inline constexpr uintptr_t Screen = 0xf;
         inline constexpr uintptr_t ScreenOnTopOfBlur = 0x10;
         inline constexpr uintptr_t Terrain = 0x1;
         inline constexpr uintptr_t Transparent = 0x9;
         inline constexpr uintptr_t TransparentCasters = 0xa;
         inline constexpr uintptr_t Water = 0x6;
    }

    namespace RenderView {
         inline constexpr uintptr_t DeviceD3D11 = 0x10;
         inline constexpr uintptr_t LightingValid = 0x278;
         inline constexpr uintptr_t SkyValid = 0x28d;
         inline constexpr uintptr_t SkyboxValid = 0x28d;
         inline constexpr uintptr_t ViewMatrix = 0x514;
         inline constexpr uintptr_t VisualEngine = 0x20;
    }

    namespace RobloxString {
         inline constexpr uintptr_t Size = 0x10;
         inline constexpr uintptr_t SsoCapacity = 0xf;
    }

    namespace RunService {
         inline constexpr uintptr_t HeartbeatFPS = 0xb8;
         inline constexpr uintptr_t HeartbeatTask = 0xd8;
    }

    namespace RunningAverageItem {
         inline constexpr uintptr_t Source = 0xc0;
         inline constexpr uintptr_t Value = 0x10;
    }

    namespace Script {
         inline constexpr uintptr_t ByteCode = 0x98;
         inline constexpr uintptr_t GUID = 0xb8;
         inline constexpr uintptr_t Hash = 0x188;
    }

    namespace ScriptContext {
         inline constexpr uintptr_t RequireBypass = 0x55d;
         inline constexpr uintptr_t RequireCtxObj = 0x100;
         inline constexpr uintptr_t RequireHop1 = 0x10;
         inline constexpr uintptr_t RequireHop2 = 0x18;
         inline constexpr uintptr_t RequireHop3 = 0x28;
    }

    namespace Seat {
         inline constexpr uintptr_t Occupant = 0x200;
    }

    namespace Sky {
         inline constexpr uintptr_t Draw = 0x42bf340;
         inline constexpr uintptr_t DrawAdv = 0x1c44010;
         inline constexpr uintptr_t DrawCube = 0x3b64400;
         inline constexpr uintptr_t DrawCubeCallA = 0xbb8db0;
         inline constexpr uintptr_t DrawCubeCallB = 0x74aad0;
         inline constexpr uintptr_t MoonAngularSize = 0x22c;
         inline constexpr uintptr_t MoonTextureId = 0xb0;
         inline constexpr uintptr_t ShaderSetup = 0x1c1f1a0;
         inline constexpr uintptr_t SkyboxBk = 0xe0;
         inline constexpr uintptr_t SkyboxDn = 0x110;
         inline constexpr uintptr_t SkyboxFt = 0x140;
         inline constexpr uintptr_t SkyboxLf = 0x170;
         inline constexpr uintptr_t SkyboxOrientation = 0x220;
         inline constexpr uintptr_t SkyboxRt = 0x1a0;
         inline constexpr uintptr_t SkyboxUp = 0x1d0;
         inline constexpr uintptr_t StarCount = 0x230;
         inline constexpr uintptr_t SunAngularSize = 0x224;
         inline constexpr uintptr_t SunTextureId = 0x200;
    }

    namespace Sound {
         inline constexpr uintptr_t IsPlaying = 0x118;
         inline constexpr uintptr_t Looped = 0x115;
         inline constexpr uintptr_t PlaybackSpeed = 0xfc;
         inline constexpr uintptr_t RollOffMaxDistance = 0x100;
         inline constexpr uintptr_t RollOffMinDistance = 0x104;
         inline constexpr uintptr_t SoundGroup = 0xd0;
         inline constexpr uintptr_t SoundId = 0xa0;
         inline constexpr uintptr_t Volume = 0x110;
    }

    namespace SpawnLocation {
         inline constexpr uintptr_t AllowTeamChangeOnTouch = 0x1d8;
         inline constexpr uintptr_t Enabled = 0x1d9;
         inline constexpr uintptr_t ForcefieldDuration = 0x1d0;
         inline constexpr uintptr_t Neutral = 0x1da;
         inline constexpr uintptr_t TeamColor = 0x1d4;
    }

    namespace SpecialMesh {
         inline constexpr uintptr_t MeshId = 0xe0;
         inline constexpr uintptr_t Offset = 0xa0;
         inline constexpr uintptr_t Scale = 0xac;
         inline constexpr uintptr_t TextureId = 0x110;
    }

    namespace StatsItem {
         inline constexpr uintptr_t Value = 0x98;
    }

    namespace SunRaysEffect {
         inline constexpr uintptr_t Enabled = 0x98;
         inline constexpr uintptr_t Intensity = 0xa0;
         inline constexpr uintptr_t Spread = 0xa4;
    }

    namespace SurfaceAppearance {
         inline constexpr uintptr_t AlphaMode = 0x1d8;
         inline constexpr uintptr_t Color = 0x1c0;
         inline constexpr uintptr_t ColorMap = 0xb0;
         inline constexpr uintptr_t EmissiveMaskContent = 0xe0;
         inline constexpr uintptr_t EmissiveStrength = 0x1dc;
         inline constexpr uintptr_t EmissiveTint = 0x1cc;
         inline constexpr uintptr_t MetalnessMap = 0x110;
         inline constexpr uintptr_t NormalMap = 0x140;
         inline constexpr uintptr_t RoughnessMap = 0x170;
    }

    namespace TaskScheduler {
         inline constexpr uintptr_t JobEnd = 0xd0;
         inline constexpr uintptr_t JobName = 0x18;
         inline constexpr uintptr_t JobStart = 0xc8;
         inline constexpr uintptr_t MaxFPS = 0xb0;
         inline constexpr uintptr_t MaxFps = 0xb0;
         inline constexpr uintptr_t Pointer = 0x8f17a58;
    }

    namespace Team {
         inline constexpr uintptr_t BrickColor = 0xa0;
         inline constexpr uintptr_t TeamColor = 0xa0;
    }

    namespace TechniqueArray {
         inline constexpr uintptr_t BeginOffset = 0x0;
         inline constexpr uintptr_t EndOffset = 0x8;
         inline constexpr uintptr_t EntryStride = 0x88;
    }

    namespace Terrain {
         inline constexpr uintptr_t ChunkMeshShape = 0x7164670;
         inline constexpr uintptr_t Component = 0x150;
         inline constexpr uintptr_t ComponentOffset = 0x150;
         inline constexpr uintptr_t Data = 0x238;
         inline constexpr uintptr_t DataOffset = 0x238;
         inline constexpr uintptr_t GrassLength = 0x1d8;
         inline constexpr uintptr_t MaterialColors = 0x4a0;
         inline constexpr uintptr_t MegaClusterInstance = 0x7089140;
         inline constexpr uintptr_t MegaClusterInstance2 = 0x7089180;
         inline constexpr uintptr_t RefCountAlloc3 = 0x7164600;
         inline constexpr uintptr_t RefCountObj2 = 0x71645d8;
         inline constexpr uintptr_t SmoothClusterGeometry = 0x721f548;
         inline constexpr uintptr_t SmoothClusterGeometry2 = 0x7220c70;
         inline constexpr uintptr_t TerrainReadOperation = 0x7089098;
         inline constexpr uintptr_t TerrainReadOperation2 = 0x70890c0;
         inline constexpr uintptr_t TerrainWriteOperation = 0x7088840;
         inline constexpr uintptr_t TerrainWriteOperation2 = 0x7088868;
         inline constexpr uintptr_t Voxel2Grid = 0x7049b00;
         inline constexpr uintptr_t Voxel2Grid2 = 0x72b12c0;
         inline constexpr uintptr_t VoxelBuffer = 0x708a618;
         inline constexpr uintptr_t VoxelBuffer2 = 0x708a658;
         inline constexpr uintptr_t WaterColor = 0x1c8;
         inline constexpr uintptr_t WaterReflectance = 0x1e0;
         inline constexpr uintptr_t WaterTransparency = 0x1e4;
         inline constexpr uintptr_t WaterWaveSize = 0x1e8;
         inline constexpr uintptr_t WaterWaveSpeed = 0x1ec;
    }

    namespace Terrain__ChunkMeshShape {
         inline constexpr uintptr_t IndexPtr = 0x38;
         inline constexpr uintptr_t TriangleCount = 0x40;
         inline constexpr uintptr_t VTableRva = 0x7164670;
         inline constexpr uintptr_t VertexCount = 0x30;
         inline constexpr uintptr_t VertexPtr = 0x20;
    }

    namespace TextButton {
         inline constexpr uintptr_t AutoButtonColor = 0x6ac;
         inline constexpr uintptr_t ContentText = 0xa48;
         inline constexpr uintptr_t Font = 0xd50;
         inline constexpr uintptr_t LineHeight = 0xb60;
         inline constexpr uintptr_t LocalizedText = 0xa48;
         inline constexpr uintptr_t MaxVisibleGraphemes = 0xd7c;
         inline constexpr uintptr_t Modal = 0x6ad;
         inline constexpr uintptr_t RichText = 0xa45;
         inline constexpr uintptr_t Selected = 0x6ae;
         inline constexpr uintptr_t Text = 0xa48;
         inline constexpr uintptr_t TextColor3 = 0xd60;
         inline constexpr uintptr_t TextDirection = 0xc00;
         inline constexpr uintptr_t TextScaled = 0xc56;
         inline constexpr uintptr_t TextSize = 0xd84;
         inline constexpr uintptr_t TextStrokeColor3 = 0xd6c;
         inline constexpr uintptr_t TextStrokeTransparency = 0xd88;
         inline constexpr uintptr_t TextTransparency = 0xd8c;
         inline constexpr uintptr_t TextTruncate = 0xd90;
         inline constexpr uintptr_t TextWrapped = 0xc58;
         inline constexpr uintptr_t TextXAlignment = 0xd94;
         inline constexpr uintptr_t TextYAlignment = 0xba8;
    }

    namespace TextLabel {
         inline constexpr uintptr_t ContentText = 0x7c8;
         inline constexpr uintptr_t Font = 0xad0;
         inline constexpr uintptr_t LineHeight = 0x8e0;
         inline constexpr uintptr_t LocalizedText = 0x7c8;
         inline constexpr uintptr_t MaxVisibleGraphemes = 0xafc;
         inline constexpr uintptr_t RichText = 0x9de;
         inline constexpr uintptr_t Text = 0x7c8;
         inline constexpr uintptr_t TextColor3 = 0xae0;
         inline constexpr uintptr_t TextDirection = 0x980;
         inline constexpr uintptr_t TextScaled = 0x9db;
         inline constexpr uintptr_t TextSize = 0xb04;
         inline constexpr uintptr_t TextStrokeColor3 = 0xaec;
         inline constexpr uintptr_t TextStrokeTransparency = 0xb08;
         inline constexpr uintptr_t TextTransparency = 0xb0c;
         inline constexpr uintptr_t TextTruncate = 0xb10;
         inline constexpr uintptr_t TextWrapped = 0x9d8;
         inline constexpr uintptr_t TextXAlignment = 0xb14;
         inline constexpr uintptr_t TextYAlignment = 0x928;
    }

    namespace Textures {
         inline constexpr uintptr_t Decal_Texture = 0x1c8;
         inline constexpr uintptr_t Texture_Texture = 0x1c8;
    }

    namespace Tool {
         inline constexpr uintptr_t CanBeDropped = 0x4a8;
         inline constexpr uintptr_t Enabled = 0x4a1;
         inline constexpr uintptr_t Grip = 0x478;
         inline constexpr uintptr_t GripForward = 0x480;
         inline constexpr uintptr_t GripPos = 0x49c;
         inline constexpr uintptr_t GripRight = 0x478;
         inline constexpr uintptr_t GripUp = 0x47c;
         inline constexpr uintptr_t ManualActivationOnly = 0x4aa;
         inline constexpr uintptr_t RequiresHandle = 0x4ab;
         inline constexpr uintptr_t TextureId = 0x338;
         inline constexpr uintptr_t Tooltip = 0x458;
    }

    namespace Types {
         inline constexpr uintptr_t AllTypes = 0x8efbf28;
    }

    namespace UIGradient {
         inline constexpr uintptr_t Color = 0x104;
         inline constexpr uintptr_t Offset = 0x128;
         inline constexpr uintptr_t Rotation = 0x130;
         inline constexpr uintptr_t Transparency = 0xc4;
    }

    namespace UnionOperation {
         inline constexpr uintptr_t AssetId = 0x2e8;
    }

    namespace UserInputService {
         inline constexpr uintptr_t WindowInputState = 0x288;
    }

    namespace Value {
         inline constexpr uintptr_t Value = 0xa0;
    }

    namespace Variant {
         inline constexpr uintptr_t Size = 0x50;
         inline constexpr uintptr_t Storage = 0x10;
    }

    namespace VehicleSeat {
         inline constexpr uintptr_t MaxSpeed = 0x210;
         inline constexpr uintptr_t Occupant = 0x1f0;
         inline constexpr uintptr_t SteerFloat = 0x214;
         inline constexpr uintptr_t ThrottleFloat = 0x218;
         inline constexpr uintptr_t Torque = 0x21c;
         inline constexpr uintptr_t TurnSpeed = 0x220;
    }

    namespace VisualEngine {
         inline constexpr uintptr_t Dimensions = 0xb10;
         inline constexpr uintptr_t FakeDataModel = 0xaf0;
         inline constexpr uintptr_t Pointer = 0x8a07518;
         inline constexpr uintptr_t RenderView = 0xc50;
         inline constexpr uintptr_t ViewMatrix = 0x1b0;
    }

    namespace VoiceChat {
         inline constexpr uintptr_t Internal = 0x72c3d90;
         inline constexpr uintptr_t Service = 0x72c31a8;
    }

    namespace VoiceChat__Internal {
         inline constexpr uintptr_t VTableRva = 0x72c3d90;
    }

    namespace VoiceChat__Service {
         inline constexpr uintptr_t VTableRva = 0x72c31a8;
    }

    namespace Weld {
         inline constexpr uintptr_t Part0 = 0x100;
         inline constexpr uintptr_t Part1 = 0x110;
    }

    namespace WeldConstraint {
         inline constexpr uintptr_t Part0 = 0xa0;
         inline constexpr uintptr_t Part1 = 0xb0;
    }

    namespace WindowInputState {
         inline constexpr uintptr_t CapsLock = 0x40;
         inline constexpr uintptr_t CurrentTextBox = 0x48;
    }

    namespace Workspace {
         inline constexpr uintptr_t CurrentCamera = 0x4a8;
         inline constexpr uintptr_t DistributedGameTime = 0x4c0;
         inline constexpr uintptr_t FindPartOnRayDescriptorRva = 0x86fc300;
         inline constexpr uintptr_t FindPartOnRayWithIgnoreListDescriptorRva = 0x86fc3e0;
         inline constexpr uintptr_t ReadOnlyGravity = 0x9f8;
         inline constexpr uintptr_t World = 0x3f8;
    }

    namespace World {
         inline constexpr uintptr_t AirProperties = 0x230;
         inline constexpr uintptr_t FallenPartsDestroyHeight = 0x20c;
         inline constexpr uintptr_t Gravity = 0x218;
         inline constexpr uintptr_t Primitives = 0x2a0;
         inline constexpr uintptr_t WorldSteps = 0x868;
         inline constexpr uintptr_t worldStepsPerSec = 0x868;
    }

    namespace WorldRoot {
         inline constexpr uintptr_t FindPartOnRayDescriptorRva = 0x86fc300;
         inline constexpr uintptr_t FindPartOnRayWithIgnoreListDescriptorRva = 0x86fc3e0;
         inline constexpr uintptr_t RaycastBoundDesc = 0x700ee60;
         inline constexpr uintptr_t RaycastBoundFn = 0x80;
         inline constexpr uintptr_t RaycastBoundFnRva = 0xca0ef0;
         inline constexpr uintptr_t RaycastDescriptorRva = 0x858fbe0;
         inline constexpr uintptr_t StepWorldRva = 0x151af70;
         inline constexpr uintptr_t VbPtr = 0xa0;
    }

    namespace global_State {
         inline constexpr uintptr_t mainthread = 0xa0;
    }

    namespace lua_State {
         inline constexpr uintptr_t base = 0x98;
         inline constexpr uintptr_t ci = 0xb8;
         inline constexpr uintptr_t global = 0xb0;
         inline constexpr uintptr_t top = 0x90;
    }

}