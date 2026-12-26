// Campaign-only relay. A repeatable button targets the relay, which targets
// a named door. Ordinary key doors and local inventory retain their own rules.
float(string doorname, string requiredkey) ex_OQuake_CheckDoorAccess = #0;

void() oasis_echo_use =
{
    local entity destination;
    if (deathmatch || coop || activator.classname != "player" || activator.health <= 0)
        return;
    if (!self.target || !self.targetname || self.target == self.targetname)
        return;
    destination = find(world, targetname, self.target);
    if (destination == world || !destination.use)
        return;

    if (self.classname == "oasis_silver_gate")
    {
        if (!ex_OQuake_CheckDoorAccess(self.targetname, "oasis_echo_silver"))
            return;
    }
    else if (self.classname == "oasis_gold_gate")
    {
        if (!ex_OQuake_CheckDoorAccess(self.targetname, "oasis_echo_gold"))
            return;
    }
    else
        return;

    // Disable re-entry before firing linked targets. Keep the relay in the
    // save so touching the same button again cannot request a second spend.
    self.use = SUB_Null;
    SUB_UseTargets();
};

void() oasis_silver_gate =
{
    self.use = oasis_echo_use;
};

void() oasis_gold_gate =
{
    self.use = oasis_echo_use;
};
