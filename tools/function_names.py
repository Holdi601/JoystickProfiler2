# Generates DB/Functions/function-names.tsv: the readable name of every catalog slot (relation names of the Setup wizard
# and Auto Group). The TSV is the source of truth; run this only for new slots and review the output by hand.
# python tools/function_names.py <repo root> <out tsv>
import json, re, sys
W = sys.argv[1]
F = W + '/EngineOnly_Runtime/DB/Functions/'
s = json.load(open(F + 'slots.json', encoding='utf-8'))
X = {
'a10_dms_up':'DMS up','a10_dms_down':'DMS down','a10_dms_left':'DMS left','a10_dms_right':'DMS right',
'afterburner':'Afterburner','ah64_cpg_iat':'CPG: IAT (auto track)','ah64_cpg_lmc':'CPG: LMC (linear motion compensation)','ah64_cpg_ofs':'CPG: IAT offset','ah64_cpg_store':'CPG: store target','ah64_cpg_update':'CPG: update',
'ah64_track_controller_x':'Sight track controller left/right','ah64_track_controller_y':'Sight track controller up/down',
'ai_give_consent':'AI crew: give consent','ai_menu_down':'AI crew menu down','ai_menu_left':'AI crew menu left','ai_menu_right':'AI crew menu right','ai_menu_up':'AI crew menu up',
'airbakeextend':'Speed brake extend','airbrake_toggle':'Speed brake (toggle)','airbrakeretract':'Speed brake retract','airbrake_axis':'Speed brake (axis)',
'ajs_a2':'Trigger safety (A2)','ajs_t1':'Target switch (T1)','antiskidoff':'Anti-skid off','antiskidon':'Anti-skid on','apu_start':'APU start','apu_stop':'APU stop','atc_engage':'Autothrottle engage',
'autopilot_altitude_hold':'Autopilot: altitude hold','autopilot_heading_hold':'Autopilot: heading hold','autopilot_attitude_hold':'Autopilot: attitude hold','autopilot_auto_hover':'Autopilot: hover hold',
'autopilot_off':'Autopilot off','autopilot_on':'Autopilot on','autopilot_pitch_off':'Autopilot pitch channel off','autopilot_pitch_on':'Autopilot pitch channel on','autopilot_roll_off':'Autopilot roll channel off','autopilot_roll_on':'Autopilot roll channel on',
'autopilot_route':'Autopilot: route','autopilot_yaw_off':'Autopilot yaw channel off','autopilot_yaw_on':'Autopilot yaw channel on','canopy_close':'Canopy close','canopy_open':'Canopy open','canopy_toggle':'Canopy (toggle)',
'clearradiation':'Clear radiation','cms_aft_panic_or_just_chaff':'Chaff (CMS back)','cms_depress_ecm':'Jammer (CMS press)','cms_fwd_start_program_or_just_flare':'Flares and chaff program (CMS forward)','cms_left':'CMS left','cms_right':'CMS right',
'comm1_up':'Radio 1: talk','comm2_down':'Radio 2: talk','comm3_aft_ics':'Intercom: talk','comm4_fwd_iff':'IFF check','dragchute':'Drag chute','dummyunbindrelation':'Unbind placeholder','easycomms':'Command menu',
'f14_dlc_aft':'Direct lift control aft','f14_dlc_fwd':'Direct lift control forward','f14_lantirn_agc_mgc':'Targeting pod: gain mode','f14_lantirn_mode_toggle':'Targeting pod: mode','f14_lantirn_pitch':'Targeting pod slew up/down','f14_lantirn_yaw':'Targeting pod slew left/right',
'f14_wing_sweep_aft':'Wing sweep aft','f14_wing_sweep_auto':'Wing sweep auto','f14_wing_sweep_bomb':'Wing sweep bomb','f14_wing_sweep_fwd':'Wing sweep forward',
'f_16_df_center_jf_nav_m2k_cmd_centerdepress':'Dogfight switch: middle','f_16_df_df_m2k_cqb_nav_mode_next':'Dogfight switch: dogfight','f_16_jf_df_m_m2k_cqa_mode_prev':'Dogfight switch: missile override',
'fbw_disconnect':'Autopilot disconnect (paddle)','flaps_toggle':'Flaps (toggle)','flapsdown':'Flaps down','flapsneutral':'Flaps middle','flapsup':'Flaps up','flaps_notch_down':'Flaps one step down','flaps_notch_up':'Flaps one step up','flaps_axis':'Flaps (axis)',
'flir_bhot_boat_fwd':'Boat switch forward','flir_ccd_boat_center_eo_on_off':'Boat switch middle','flir_whot_boat_aft':'Boat switch back','formlightsaxis':'Formation lights (axis)',
'fov_toggle_china_hat_fwd':'China hat forward','reset_curser_fov_out_lss_china_aft':'China hat back','gear_toggle':'Landing gear (toggle)','gearin':'Landing gear up','gearout':'Landing gear down',
'gun_safety_lever_toggle':'Gun safety (toggle)','gunarm':'Gun armed','gunsafe':'Gun safe','hcu_x':'Hand control unit left/right','hcu_y':'Hand control unit up/down','hideaimingarrow':'Hide aiming arrow','hmd_axis':'Helmet display brightness',
'instrumentlightsaxis1':'Instrument lights (axis 1)','instrumentlightsaxis2':'Instrument lights (axis 2)','instrumentlightsaxis3':'Instrument lights (axis 3)',
'jettison_cover_weapons':'Jettison cover','jettison_fuel':'Fuel dump','jettison_weapons':'Jettison stores','jettisonlfus':'Jettison left fuselage station','jettisonrack':'Jettison racks','jettisonrfus':'Jettison right fuselage station','jettisonsafe':'Jettison safe','jettisonstores':'Jettison stores (all)','jettiston_selective':'Jettison selected',
'kneeboard_next_pg':'Kneeboard: next page','kneeboard_previous_pg':'Kneeboard: previous page','kneeboard_toggle':'Kneeboard (show / hide)','laser_1nd_detent':'Laser (first detent)','launchbarextend':'Launch bar extend','launchbarretract':'Launch bar retract','launchweapon':'Weapon release',
'left_engine_start':'Left engine start','left_engine_stop':'Left engine stop','right_engine_start':'Right engine start','right_engine_stop':'Right engine stop',
'lights_ext_aar':'Refuelling lights dimmer','lights_ext_aar_2':'Refuelling lights brighter','lights_ext_collision_off':'Anti-collision lights off','lights_ext_collision_on':'Anti-collision lights on',
'lights_ext_landing_taxi_off':'Landing / taxi lights off','lights_ext_landing_taxi_off1':'Landing / taxi lights off (second switch)','lights_ext_landing_taxi_on':'Landing / taxi lights on','lights_ext_landing_taxi_on1':'Landing / taxi lights: second setting (taxi / land)',
'lights_ext_navigation_off':'Navigation lights off','lights_ext_navigation_off1':'Navigation lights off (second switch)','lights_ext_navigation_on':'Navigation lights on','lights_ext_navigation_on1':'Navigation lights: second setting (dim / flash)',
'lights_ext_off':'Exterior lights off','lights_ext_on':'Exterior lights on','lights_ext_formation':'Formation lights dimmer','lights_ext_formation_2':'Formation lights brighter','lights_in_flashlight':'Flashlight',
'lights_in_flood':'Flood lights dimmer','lights_in_flood_2':'Flood lights brighter','lights_in_flood1':'Flood lights 1 dimmer','lights_in_flood1_2':'Flood lights 1 brighter','lights_in_flood2':'Flood lights 2 dimmer','lights_in_flood2_2':'Flood lights 2 brighter',
'lights_in_instrument':'Instrument lights dimmer','lights_in_instrument_2':'Instrument lights brighter','lights_in_instrument1':'Instrument lights 1 dimmer','lights_in_instrument1_2':'Instrument lights 1 brighter','lights_in_instrument2':'Instrument lights 2 dimmer','lights_in_instrument2_2':'Instrument lights 2 brighter','lights_in_instrument3':'Instrument lights 3 dimmer','lights_in_instrument3_2':'Instrument lights 3 brighter',
'lights_all_toggle':'All lights (toggle)',
'master_arm_off':'Master arm off','master_arm_on':'Master arm on','master_arm_toggle':'Master arm (toggle)','mi24gointoaiming':'Operator: aiming station',
'mig_21_radar_locked_beam_off':'Radar: locked beam off','mig_21_radar_locked_beam_on':'Radar: locked beam on','mig_21_radar_low_alt_filter':'Radar: low altitude filter','mig_21_radar_low_speed_target':'Radar: low speed target','mig_21_radar_passive':'Radar: passive','mig_21_radar_weather':'Radar: weather',
'mode_a2a_bvr':'Master mode: air to air','mode_a2a_cas':'Master mode: dogfight','mode_a2g':'Master mode: air to ground','mode_hmd':'Helmet display (toggle)','mode_ldg':'Master mode: landing','mode_nav':'Master mode: navigation','mode_to':'Master mode: take-off',
'nosewheel_steering_lasing_2nd_detent':'Nosewheel steering','nosewheel_steering_axis':'Nosewheel steering (axis)','nozzle_angle_mixture_control':'Mixture / nozzle angle','nvg':'Night vision goggles','nvg_bright':'Night vision dimmer','nvg_bright_2':'Night vision brighter','nvg_mode_1':'Night vision mode 1','nvg_mode_2':'Night vision mode 2',
'parkbreakccw':'Parking brake (turn left)','parkbreakcw':'Parking brake (turn right)','parkbreakpull':'Parking brake on','parkbreakstow':'Parking brake off','pitch':'Pitch','positionlightaxis':'Position lights (axis)',
'radar_gunsight_rng':'Gunsight range -','radar_gunsight_rng_2':'Gunsight range +','radar_azimuth_left':'Radar azimuth left','radar_azimuth_right':'Radar azimuth right','radar_bars_decrease':'Radar bars fewer','radar_bars_increase':'Radar bars more',
'radar_cone_change':'Radar range -','radar_cone_change_2':'Radar range +','radar_elevation_auto':'Radar elevation auto','radar_elevation_down':'Radar elevation down','radar_elevation_up':'Radar elevation up','radar_elint':'Radar: ELINT','radar_eo_on':'Radar: electro-optical',
'radar_frequency_down':'Radar frequency down','radar_frequency_up':'Radar frequency up','radar_lock':'Radar lock','radar_next_mode_f1':'Radar mode: next','radar_on':'Radar on','radar_prev_mode_f1':'Radar mode: previous','radar_silent':'Radar silent','radar_tws_rws_toggle':'Radar TWS / RWS (toggle)','radar_unlock':'Radar unlock','radar_elevation_axis':'Radar elevation (axis)','man_range_axis':'Manual range knob (axis)','cms_dispense_button':'Chaff and flares: dispense button (slap switch)',
'radiator_close':'Radiator close','radiator_open':'Radiator open','radiator_axis':'Radiator (axis)','refuel_probe_in':'Refuelling probe in','refuel_probe_out':'Refuelling probe out','reverse_thrust':'Thrust reverser','roll':'Roll',
'rpm_control':'Propeller RPM','rpm_decrease':'Propeller RPM -','rpm_increase':'Propeller RPM +','throttle_up_button':'Throttle up (button)','throttle_down_button':'Throttle down (button)','rudder':'Rudder','salute':'Salute',
'select_gun':'Select gun','select_heater':'Select heat-seeking missile','select_mrm':'Select radar missile','select_mrm_2':'Select radar missile (second switch)','select_off':'Weapon select off',
'sensor_select_aft':'Sensor select back','sensor_select_depress_fov_zoom_out':'Sensor select press','sensor_select_fwd_ins_mis_uncage':'Sensor select forward','sensor_select_left':'Sensor select left','sensor_select_right':'Sensor select right',
'set3rdseat':'Seat 3','set4thseat':'Seat 4','setpilotseat':'Pilot seat','setwsorioseat':'Back seat',
'space_speed_limiter':'Speed limiter','space_strafe_fwdaft':'Forward / back thrust','space_strafe_hor':'Strafe left / right','space_strafe_ver':'Strafe up / down','space_yaw':'Yaw axis',
'tailhook_down':'Tail hook down','tailhook_toggle':'Tail hook (toggle)','tailhook_up':'Tail hook up','tailwheel_lock':'Tailwheel lock',
'target_management_system_down':'Target switch (TMS) down','target_management_system_left':'Target switch (TMS) left','target_management_system_press':'Target switch (TMS) press','target_management_system_right':'Target switch (TMS) right','target_management_system_up':'Target switch (TMS) up',
'tdc_horizontal':'TDC slew left/right','tdc_vertical':'TDC slew up/down','tdc_vertical_inv':'TDC slew up/down','tdc_slew_up':'TDC slew up','tdc_slew_down':'TDC slew down','tdc_slew_left':'TDC slew left','tdc_slew_right':'TDC slew right','tdc_depress':'TDC press (designate)',
'tgpcameraon':'Targeting pod camera on','throttlef1':'Throttle (one lever)','throttlejeffmirage21':'Throttle (one lever)','throttleleft':'Throttle left','throttleleft29':'Throttle left','throttleleftj11':'Throttle left','throttleleftnonab':'Throttle left (no afterburner)',
'throttleright':'Throttle right','throttleright29':'Throttle right','throttlerightj11':'Throttle right','throttlerightnonab':'Throttle right (no afterburner)',
'toggle_crew_ai':'AI crew (toggle)','toggle_units':'Units (toggle)','trigger1ststage':'Trigger: first stage','trigger2ndstage':'Fire gun','trim_nosedown':'Trim nose down','trimleft':'Trim left wing down','trimmerset':'Trimmer (helicopter)','trimnoseup':'Trim nose up','trimreset':'Trim reset','trimright':'Trim right wing down',
'trimrudderleft':'Rudder trim left','trimrudderright':'Rudder trim right','trim_axis_aileron':'Aileron trim (axis)','trim_axis_elevator':'Elevator trim (axis)','trim_axis_rudder':'Rudder trim (axis)',
'tws_man':'Radar TWS manual','uncage':'Missile seeker uncage','weaponselector1':'Weapon select 1','weaponselector2':'Weapon select 2','weaponselector3':'Weapon select 3','weaponselector4':'Weapon select 4','weaponselector5_ground_gun':'Weapon select 5 (ground gun)',
'wheelbrakeleftanalog':'Wheel brake left','wheelbrakeleftanaloginv':'Wheel brake left','wheelbrakerightanalog':'Wheel brake right','wheelbrakerightanaloginv':'Wheel brake right','wheelbrakes_button':'Wheel brake','wheelbrakesanalog':'Wheel brake',
'wingfoldcenter':'Wing fold middle','wingfoldfold':'Wing fold','wingfoldspread':'Wing spread','wingfoldstow':'Wing fold stow','wingspan_decr_target_size_decrease':'Gunsight target size -','wingspan_incr_target_size_increase':'Gunsight target size +',
'wp_decrease':'Previous waypoint','wp_increment':'Next waypoint','zoom':'Zoom',
'view_snap_forward':'Look forward','view_snap_back':'Look back','view_snap_left':'Look left','view_snap_right':'Look right','view_look_horizontal':'Look left/right (axis)','view_look_vertical':'Look up/down (axis)',
'view_center':'View recenter','view_cockpit':'Cockpit view','view_external':'Outside view','view_padlock':'Padlock view',
'altimeter_baro_local':'Altimeter: local pressure','altimeter_baro_std':'Altimeter: standard pressure','altimeter_baro':'Altimeter pressure +','altimeter_baro_2':'Altimeter pressure -','autobrake':'Autobrake +','autobrake_2':'Autobrake -',
'autothrottle_disconnect':'Autothrottle disconnect','autothrottle_toga':'Autothrottle TOGA','bomb_bay_doors':'Bomb bay doors','com1_swap':'COM1 frequency swap','nav1_swap':'NAV1 frequency swap','cargo_drop_sling':'Cargo drop / sling',
'magnetos':'Magnetos +','magnetos_2':'Magnetos -','magnetos_both':'Magnetos both','magnetos_l':'Magnetos left','magnetos_off':'Magnetos off','magnetos_r':'Magnetos right','magnetos_start':'Magnetos start',
'pitch_down_button':'Pitch down (button)','pitch_up_button':'Pitch up (button)','roll_left_button':'Roll left (button)','roll_right_button':'Roll right (button)','yaw_left_button':'Yaw left (button)','yaw_right_button':'Yaw right (button)','twist_yaw':'Yaw (twist)',
'condition_lever_axis':'Condition lever',
'anti_ice_engine':'Anti-ice: engine','anti_ice_propeller':'Anti-ice: propeller','anti_ice_windshield':'Anti-ice: windshield','anti_ice_wing':'Anti-ice: wing',
'space_light':'Ship lights (toggle)','space_power_triangle_max_engine':'Power to engines','space_power_triangle_max_shield':'Power to shields','space_power_triangle_max_weapons':'Power to weapons','space_power_triangle_reset':'Power distribution reset',
'space_panel_comms':'Comms panel','space_panel_left':'Left panel','space_panel_right':'Right panel','space_panel_role':'Role panel','space_panel_tab_next':'Panel: next tab','space_panel_tab_prev':'Panel: previous tab',
'space_target_hostile_next':'Next hostile target','space_target_closest_hostile':'Nearest hostile target','space_missile_cycle':'Next missile','space_missile_increase':'Missiles: arm one more','space_missile_decrease':'Missiles: arm one less',
'space_look_ahead_toggle':'Look-ahead (toggle)','space_lead_lag_cycle':'Lead / lag reticle (cycle)','space_cycle_gimbal':'Gimbal mode (cycle)','space_cycle_camera_view':'Camera view (cycle)','space_g_safety':'G-safety (toggle)','space_decouple':'Decoupled mode (toggle)',
'space_quantum_engage':'Quantum drive engage','space_quantum_travel_system':'Quantum travel mode','space_gear_down':'Landing gear down','space_gear_up':'Landing gear up','space_lock_doors':'Doors lock','space_unlock_doors':'Doors unlock',
'space_shield_back':'Shields to back','space_shield_front':'Shields to front','space_shield_left':'Shields to left','space_shield_right':'Shields to right',
'electrics_battery_alternator':'Battery and alternator',
}
ACR = {'apu','atc','hud','mfd','ufc','tgp','fcs','ins','nvg','ptt','tms','dms','cms','ecm','rwr','ils','iff','com1','nav1','vs','toga','ai','fpl','obs','cdi','pfd','clr','ent','msg','g1000','ns430','vtol','ui','emcon','fsd','scb','hmd','dl','vhf','uhf','fm','adf','tacan','ils','dme','gps','egi','tws','rws','lgb','fcr','ccrp','ccip','ap','ecs','fuel','sas'}
ACR -= {'fuel'}
def plain(name, id):
    t = name.strip()
    t = re.sub(r'__+', ' ', t)
    t = t.replace('_', ' ')
    if ' ' not in t:
        t = re.sub(r'(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])', ' ', t)
    if re.match(r'^(Electrics|Autopilot|Anti-Ice|Firefighting|Cockpit Interaction|Lights)\b', t):
        t = re.sub(r'\s*-\s*', ': ', t, count=1)
    words = t.split()
    out = []
    for i, w in enumerate(words):
        lw = w.lower()
        if lw in ACR:
            out.append(w.upper())
        elif i == 0:
            out.append(w[:1].upper() + w[1:].lower())
        else:
            out.append(lw)
    t = ' '.join(out)
    if id.startswith('space_'):
        t = re.sub(r'^space\s*', '', t, flags=re.I)
    t = t.replace(' :', ':')
    return t[:1].upper() + t[1:]
rows = []
for x in s:
    i = x['id']
    n = X.get(i) or plain(x['name'], i)
    m = None if i == 'ufc' else re.match(r'mfd_(left|right|center_right|center)_([lrbt])(\d+)$', i)
    if m:
        n = {'left':'Left','right':'Right','center':'Centre','center_right':'Centre right'}[m.group(1)] + ' display button ' + m.group(2).upper() + m.group(3)
    if i.startswith('g1000_'):
        n = 'G1000 ' + ('MFD' if '_mfd_' in i else 'PFD') + ' ' + i.split('_')[-1].upper()
    if i.startswith('ns430_'):
        n = 'NS430 ' + i[6:].upper().replace('_2', '+').replace('DIRECTTO', 'Direct-to')
    if i == 'ufc':
        n = 'Keypad -'
    if i.startswith('ufc_'):
        k = i[4:]
        # (owner list 2026-11-28) the keys of a cockpit keypad (UFC, ICP, CDU, KU, PVI ...) by what they are, not by the A-10C's UFC
        keys = {'2':'+','2_2':'2','clear':'CLEAR','enter':'ENTER','dot':'point','divide':'/','multiply':'*','space':'space'}
        if len(k) == 1 or k in keys:
            n = 'Keypad ' + keys.get(k, k.upper())
            rows.append((i, n, x['name']))
            continue
        n = 'UFC ' + {'':'-','2':'+','2_2':'2','clear':'CLR','enter':'ENT','onoff':'ON/OFF','mastercaution':'master caution','modeup':'mode up','modedown':'mode down','modeleft':'mode left','moderight':'mode right'}.get(k, k.upper() if len(k) <= 4 else k)
    rows.append((i, n, x['name']))
open(sys.argv[2], 'w', encoding='utf-8', newline='\n').write(''.join('%s\t%s\n' % r[:2] for r in rows))
