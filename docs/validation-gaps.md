# Validation methods and gaps

This editable ledger lists how each active requirement is checked. Add at
least one row for **every active requirement** in `docs/Requirements/`,
including requirements with automated tests. This file is yours to edit;
bundle updates do not overwrite it.

The ledger describes validation methods. It does not record that a test ran
or passed. Use test-run reports and the evidence matrix to review actual
outcomes. Follow the [installed Governance policy](../governance.md).

| Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
| --- | --- | --- | --- | --- | --- | --- |
| FEAT-22-001 | portable automated | `OciBlobRedirectTests.Missing_redirect_target_is_rejected` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciBlobRedirectTests.Redirects_resolve_relative_paths_and_confine_bearer_credentials_to_registry_origin` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciBlobRedirectTests.Unsafe_redirect_targets_are_rejected` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciManifestResolverTests.Invalid_platform_and_cancellation_fail_before_fetch` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciManifestResolverTests.Invalid_root_digest_fails_before_any_child_fetch` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciManifestResolverTests.Invalid_selected_manifest_size_or_digest_fails_without_a_result` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciManifestResolverTests.Oversized_platform_descriptor_is_rejected_before_fetching_it` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciManifestResolverTests.Platform_manifest_media_type_must_match_its_descriptor` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-001 | portable automated | `OciManifestResolverTests.Verified_resolution_returns_direct_or_selected_image_descriptors` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Absent_runtime_values_remain_empty` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Configuration_requires_the_requested_platform_and_retains_layer_order` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Duplicate_json_properties_and_invalid_layer_count_are_rejected` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Invalid_diff_id_is_rejected_when_layer_count_matches` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Invalid_platform_or_layer_identities_are_rejected` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Invalid_runtime_values_are_rejected` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Runtime_environment_and_working_directory_are_retained_without_mutation` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-002 | portable automated | `OciImageConfigTests.Runtime_value_limits_are_enforced` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Anonymous_challenge_exchanges_exact_scope_and_keeps_tokens_off_cross_origin_redirects` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Anonymous_manifest_resolution_verifies_index_and_selected_image_without_blob_requests` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Caller_cancellation_during_token_read_is_not_reported_as_timeout` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Caller_token_response_bound_rejects_oversized_tokens_before_authorized_retry` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Image_metadata_resolution_verifies_redirected_config_without_downloading_layers` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Invalid_image_configuration_is_rejected_without_layer_requests` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Invalid_input_and_precancellation_never_contact_the_registry` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Manifest_redirects_and_excessive_blob_redirects_fail_closed` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Metadata_deadline_and_cancellation_stop_stalled_bodies` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Metadata_deadline_rejects_invalid_values` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Oversized_manifest_is_rejected_with_or_without_a_content_length` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Same_origin_blob_redirect_can_receive_the_registry_bearer` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Selected_manifest_descriptor_size_mismatch_is_rejected` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Token_deadline_cancels_stalled_response_body_without_authorized_retry` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Token_response_bound_must_be_positive_and_not_exceed_exchange_maximum` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Too_many_layers_are_rejected_before_fetching_configuration` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Untrusted_realm_or_wrong_scope_is_rejected_without_token_contact` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciAnonymousPullSessionTests.Unverified_root_manifest_is_rejected_before_fetching_children` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciTestRegistryTests.Fake_registry_copies_responses_and_rejects_authorization_and_cancellation` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciTestRegistryTests.Fake_registry_refuses_unknown_origins_and_never_uses_network` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciTestRegistryTests.Fake_registry_rejects_requests_after_history_limit` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-003 | portable automated | `OciTestRegistryTests.Fake_registry_returns_configured_responses_and_records_requests` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-004 | portable automated | `OciBlobStorePullerTests.Cancellation_during_streaming_discards_the_incomplete_ingest` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-004 | portable automated | `OciBlobStorePullerTests.Concurrent_corrupt_publisher_is_not_trusted_after_ingestion` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-004 | portable automated | `OciBlobStorePullerTests.Corrupt_cached_blob_fails_without_contacting_registry` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-004 | portable automated | `OciBlobStorePullerTests.Invalid_descriptor_precancellation_and_response_length_fail_without_publication` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-004 | portable automated | `OciBlobStorePullerTests.Invalid_stream_does_not_publish_or_leave_an_ingest_file` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-004 | portable automated | `OciBlobStorePullerTests.Redirected_blob_is_verified_published_and_reused_without_a_new_request` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-005 | portable automated | `OciAnonymousImagePullerTests.Cancellation_before_pull_does_not_request_or_publish_content` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-005 | portable automated | `OciAnonymousImagePullerTests.Invalid_image_layer_fails_without_a_committed_snapshot` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-005 | portable automated | `OciAnonymousImagePullerTests.Invalid_layer_deadline_is_rejected_before_any_registry_request` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-005 | portable automated | `OciAnonymousImagePullerTests.Stalled_layer_body_is_cancelled_without_publishing_a_blob_or_snapshot` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-005 | portable automated | `OciAnonymousImagePullerTests.Verified_image_is_unpacked_and_warm_pull_reuses_blob_and_chain` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-006 | portable automated | `OciAnonymousImagePullerTests.Invalid_ownership_shift_is_rejected_before_any_registry_request` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-007 | portable automated | `DependencyDirectionTests.Mauve_Oci_references_only_the_base_class_library` | Mauve.Oci maintainers |  | .NET 11 |  |
| FEAT-22-007 | portable automated | `DependencyDirectionTests.Mauve_Oci_Storage_never_references_Fleet_or_Build_assemblies` | Mauve.Oci maintainers |  | .NET 11 |  |

Use one row for each validation method. The method must be one of
**missing**, **manual**, **portable automated**,
**environment-gated automated**, or **waived**. List the applicable target
IDs, or leave the target cell empty when the method applies to every target
for that requirement.

Link to the test or procedure. Name any required environment or other
prerequisite. Keep run results separate from the planned method. A missing
or unavailable check is a gap, not a pass. A non-C# automated check must
link to a procedure file in this repository.

A waiver needs an approver, an owner, a reason, and an expiry. Record
`approver: Name; reason: Explanation; expiry: YYYY-MM-DD` in the final
column. A waiver accepts a gap; it does not turn the requirement into a
passing test.

The source declaration check validates the ledger but does not combine it
with test-run reports. The evidence matrix can combine the ledger with TRX,
manual, and procedure reports. It is report-only unless you run it with
`--verify`. See the
[Mauve.Governance validation-target guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/validation-targets.md).
