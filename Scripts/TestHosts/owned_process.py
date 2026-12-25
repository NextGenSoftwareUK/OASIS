"""Facts about a process a test host started."""
import os
from pathlib import Path


def open_links(pid, proc=Path("/proc"), readlink=os.readlink):
    """The targets of the process's open descriptors (files, "socket:[inode]" and so on).

    A descriptor that closes between being listed and being read is not open, so it is left out. A process that has
    exited raises, as listing its descriptors does.
    """
    links = set()
    for descriptor in (proc / str(pid) / "fd").iterdir():
        try:
            links.add(readlink(descriptor))
        except FileNotFoundError:
            continue
    return links
