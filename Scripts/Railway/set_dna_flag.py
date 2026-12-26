"""Set one boolean setting inside a Railway service's OASIS_DNA_JSON (text edit, nothing else changes).

Only the first `"Enabled"`-style key after the named section is changed, comments and other values are kept, and no DNA
content is printed. Run from the repo root (linked to the Railway project with `railway link`).
By default the variable is written with --skip-deploys (the new value applies at the service's next deploy);
pass --deploy to let Railway redeploy the service now.

Usage: py -3 Scripts/Railway/set_dna_flag.py <environment> "<service>" <Section> <Key> <true|false> [--deploy]
Example: py -3 Scripts/Railway/set_dna_flag.py dev "WEB4 OASIS API" AccessLog Enabled true --deploy
Remember: also change the repo DNA copies (Default, Development, System, harness copies, STAR template) and the other
Railway environments if they should match (see AGENTS.md, OASISDNA sync rule).
"""
import json
import re
import subprocess
import sys

args = [a for a in sys.argv[1:] if not a.startswith("--")]
deploy = "--deploy" in sys.argv
if len(args) != 5 or args[4] not in ("true", "false"):
    raise SystemExit(__doc__)
env, service, section, key, value = args


def railway(*a, **kw):
    return subprocess.run(["railway", *a], capture_output=True, text=True, shell=(sys.platform == "win32"), **kw)


got = railway("variables", "--service", service, "--environment", env, "--json")
if got.returncode:
    raise SystemExit("railway variables failed: " + got.stderr.strip()[:200])
variables = json.loads(got.stdout)
pat = re.compile(r'("%s"\s*:\s*\{[^{}]*?"%s"\s*:\s*)(true|false)' % (re.escape(section), re.escape(key)), re.S)
# The DNA may be split over OASIS_DNA_JSON and OASIS_DNA_JSON_2: find the part that holds the section.
name = next((n for n in ("OASIS_DNA_JSON", "OASIS_DNA_JSON_2") if n in variables and pat.search(variables[n])), None)
if not name:
    raise SystemExit("section/key not found in OASIS_DNA_JSON or OASIS_DNA_JSON_2")
text = variables[name]
m = pat.search(text)
if m.group(2) == value:
    print("already", value)
    raise SystemExit(0)
new = text[: m.start(2)] + value + text[m.end(2):]
if len(new) > 32000:
    raise SystemExit("variable is over Railway's size limit")
cmd = ["variable", "set", name, "--stdin", "--service", service, "--environment", env]
if not deploy:
    cmd.append("--skip-deploys")
done = railway(*cmd, input=new)
print("set" if not done.returncode else "failed: " + done.stderr.strip()[:200])
