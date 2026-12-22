"""Generate a new random Security.SecretKey (the login signing key) for one environment and write it into every
service's OASIS_DNA_JSON with rotate_dna_secret.py. Run by David. The key is never printed, logged or saved.
Each environment gets its own key. Everyone signed in to that environment is signed out once it redeploys.
  python rotate_login_key.py --env dev --dry-run
  python rotate_login_key.py --env dev
"""
import os, secrets, subprocess, sys
args = sys.argv[1:]
if "--env" not in args or args.count("--env") != 1:
    sys.exit("Give exactly one --env (dev, staging or prod), so each environment gets its own key.")
env = dict(os.environ, OASIS_ROTATION_NEW_KEY=secrets.token_hex(48))
here = os.path.dirname(os.path.abspath(__file__))
sys.exit(subprocess.call([sys.executable, os.path.join(here, "rotate_dna_secret.py"),
                          "--path", "OASIS.Security.SecretKey", "--single-path",
                          "--value-env", "OASIS_ROTATION_NEW_KEY", *args], env=env))
