using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace BannerlordRadio
{
    internal sealed class RadioGamePause
    {
        private MissionState _mission;
        private Campaign _campaign;
        private bool _missionWasPaused;
        private bool _ownsEnginePause;
        private CampaignTimeControlMode _campaignMode;

        internal bool Update(bool expanded)
        {
            var state = GameStateManager.Current?.ActiveState;
            var mission = expanded ? state as MissionState : null;
            var campaign = expanded && state is MapState ? Campaign.Current : null;

            if (_mission != mission || _campaign != campaign)
            {
                Release();
                _mission = mission;
                _campaign = campaign;
                _missionWasPaused = mission?.Paused ?? false;
                if (campaign != null)
                    _campaignMode = campaign.TimeControlMode;
            }

            if (mission != null)
            {
                mission.Paused = true;
                if (!MBCommon.IsPaused)
                {
                    MBCommon.PauseGameEngine();
                    _ownsEnginePause = true;
                }
                return true;
            }

            if (campaign == null)
                return false;

            campaign.TimeControlMode = CampaignTimeControlMode.Stop;
            return campaign.TimeControlMode == CampaignTimeControlMode.Stop ||
                   campaign.TimeControlMode == CampaignTimeControlMode.FastForwardStop;
        }

        internal void Release()
        {
            if (_mission != null)
                _mission.Paused = _missionWasPaused;
            if (_ownsEnginePause && MBCommon.IsPaused)
                MBCommon.UnPauseGameEngine();
            if (_campaign != null && _campaign.TimeControlMode == CampaignTimeControlMode.Stop)
                _campaign.TimeControlMode = _campaignMode;
            _mission = null;
            _campaign = null;
            _ownsEnginePause = false;
        }
    }
}
