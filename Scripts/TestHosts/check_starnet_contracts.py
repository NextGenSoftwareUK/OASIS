"""Reject missing, skipped or failed STARNET catalogue and release regression evidence."""

import argparse
from collections import Counter
from xml.etree import ElementTree

REQUIRED = {
    'catalogue': {
        'Only_a_successful_empty_runtime_catalogue_can_consult_the_active_index': 1,
        'Binary_upload_requires_the_exact_series_version_and_release_index': 1,
        'Package_recovery_requires_a_matching_provider_key': 7,
    },
    'star': {
        'RuntimePublicationRequiresTheExactRegisteredRelease': 1,
        'RuntimeReceiptRequiresAReadablePackageWithThePublishedLength': 1,
        'AnonymousInventoryReturnsAnExplicitListEvenWhenEmpty': 1,
        'AnonymousInventoryDetailKeepsStatusWithoutProviderDiagnostics': 2,
        'AnonymousInventoryExceptionsReturnOnlyAPublicError': 1,
        'InventoryVisibilityRequiresAnActiveRegisteredReleaseOutsideTheOwnerScope': 1,
        'AnonymousInventoryMissingResultsDoNotBecomeNoContent': 2,
        'InventoryLoadErrorsNeverBecomeEmptySuccesses': 1,
    },
}


def verify(group, report):
    results = ElementTree.parse(report).findall('.//{*}UnitTestResult')
    if any(row.get('outcome') != 'Passed' for row in results):
        raise ValueError(f'{group} has an unpassed contract test.')
    # VSTest can return success even when a filter selects no tests.
    names = {row.get('testName', '') for row in results}
    counts = Counter(name.partition('(')[0].rsplit('.', 1)[-1] for name in names)
    for method, minimum in REQUIRED[group].items():
        if counts[method] < minimum:
            raise ValueError(f'{group} requires {minimum} distinct passing cases for {method}.')
    return len(results)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('group', choices=REQUIRED)
    parser.add_argument('report')
    args = parser.parse_args()
    print(f'{args.group} verified {verify(args.group, args.report)} passing contract tests.')
