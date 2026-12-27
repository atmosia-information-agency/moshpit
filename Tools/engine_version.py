"""The server's engine project specifies which stock client the launcher should use."""

import re
import xml.etree.ElementTree as ET
from pathlib import Path


def get_engine_version() -> str:
    props = Path(__file__).resolve().parents[1] / 'RobustToolbox/MSBuild/Robust.Engine.Version.props'
    version = ET.parse(props).findtext('PropertyGroup/Version')
    if not version or not re.fullmatch(r'\d+\.\d+\.\d+', version):
        raise ValueError(f'Invalid client engine version in {props}')
    return version
